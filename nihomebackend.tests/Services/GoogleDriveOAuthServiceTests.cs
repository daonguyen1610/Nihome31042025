using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Net;
using System.Text;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using NihomeBackend.Services.GoogleDrive;

namespace nihomebackend.tests.Services;

public sealed class GoogleDriveOAuthServiceTests
{
    [Fact]
    public async Task SettingsStore_EncryptsSecretsAndNeverReturnsThemToAdmin()
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());

        await store.UpdateAsync(ValidConfiguration("client-secret-value"), 7);
        await store.SaveRefreshTokenAsync("refresh-token-value", "admin@example.com", 7, string.Empty);

        var persisted = await db.GoogleDriveCredentials.AsNoTracking().SingleAsync();
        Assert.Equal(1, persisted.Id);
        Assert.NotEqual("refresh-token-value", persisted.ProtectedRefreshToken);
        Assert.NotEqual("client-secret-value", persisted.ProtectedClientSecret);
        var runtime = await store.GetRuntimeAsync();
        Assert.Equal("refresh-token-value", runtime.RefreshToken);
        Assert.Equal("client-secret-value", runtime.ClientSecret);
        var admin = await store.GetAdminAsync();
        Assert.True(admin.HasClientSecret);
        Assert.True(admin.HasRefreshToken);
        Assert.Equal("admin@example.com", persisted.AccountEmail);
        Assert.Equal(7, persisted.ConnectedByUserId);
    }

    [Fact]
    public async Task SettingsStore_WhenDatabaseIsEmpty_ReturnsDisabledDefaults()
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());

        var runtime = await store.GetRuntimeAsync();
        var admin = await store.GetAdminAsync();

        Assert.False(runtime.Enabled);
        Assert.Empty(runtime.ClientId);
        Assert.Empty(runtime.RefreshToken);
        Assert.False(runtime.DeleteDriveFilesOnWebDelete);
        Assert.True(runtime.DeleteWebRecordsOnDriveDelete);
        Assert.False(admin.HasClientSecret);
        Assert.False(admin.HasRefreshToken);
        Assert.False(admin.DeleteDriveFilesOnWebDelete);
        Assert.True(admin.DeleteWebRecordsOnDriveDelete);
    }

    [Fact]
    public async Task SettingsStore_PersistsDeletionSynchronizationDirections()
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        var request = ValidConfiguration("client-secret-value");
        request.DeleteDriveFilesOnWebDelete = true;
        request.DeleteWebRecordsOnDriveDelete = false;

        var saved = await store.UpdateAsync(request, 7);
        var runtime = await store.GetRuntimeAsync();

        Assert.True(saved.DeleteDriveFilesOnWebDelete);
        Assert.False(saved.DeleteWebRecordsOnDriveDelete);
        Assert.True(runtime.DeleteDriveFilesOnWebDelete);
        Assert.False(runtime.DeleteWebRecordsOnDriveDelete);
    }

    [Fact]
    public async Task SettingsStore_BlankSecretOnUpdate_PreservesEncryptedSecret()
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        var first = await store.UpdateAsync(ValidConfiguration("client-secret-value"), 7);
        var protectedSecret = (await db.GoogleDriveCredentials.AsNoTracking().SingleAsync()).ProtectedClientSecret;
        var update = ValidConfiguration();
        update.RowVersion = first.RowVersion;
        update.ApplicationName = "Updated Nicon Drive";

        var result = await store.UpdateAsync(update, 8);

        Assert.True(result.HasClientSecret);
        Assert.Equal(protectedSecret, (await db.GoogleDriveCredentials.AsNoTracking().SingleAsync()).ProtectedClientSecret);
        Assert.Equal("client-secret-value", (await store.GetRuntimeAsync()).ClientSecret);
    }

    [Fact]
    public async Task SettingsStore_ChangingClientIdWithoutNewSecret_IsRejected()
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        var current = await store.UpdateAsync(ValidConfiguration("client-secret-value"), 7);
        var update = ValidConfiguration();
        update.RowVersion = current.RowVersion;
        update.ClientId = "456.apps.googleusercontent.com";

        await Assert.ThrowsAsync<GoogleDriveSettingsValidationException>(() =>
            store.UpdateAsync(update, 8));

        var runtime = await store.GetRuntimeAsync();
        Assert.Equal("123.apps.googleusercontent.com", runtime.ClientId);
        Assert.Equal("client-secret-value", runtime.ClientSecret);
    }

    [Fact]
    public async Task SettingsStore_ChangingOAuthIdentity_RemovesExistingRefreshToken()
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        var first = await store.UpdateAsync(ValidConfiguration("client-secret-value"), 7);
        await store.SaveRefreshTokenAsync("refresh-token-value", "owner@example.com", 7, string.Empty);
        var current = await store.GetAdminAsync();
        var update = ValidConfiguration("replacement-secret");
        update.RowVersion = current.RowVersion;
        update.ClientId = "456.apps.googleusercontent.com";

        var result = await store.UpdateAsync(update, 8);

        Assert.False(result.HasRefreshToken);
        Assert.Null(result.AccountEmail);
        Assert.Empty((await store.GetRuntimeAsync()).RefreshToken);
    }

    [Fact]
    public async Task SettingsStore_ClearRefreshToken_RemovesOnlyConnectionMetadata()
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        await store.UpdateAsync(ValidConfiguration("client-secret-value"), 7);
        await store.SaveRefreshTokenAsync("refresh-token-value", "owner@example.com", 7, string.Empty);
        var current = await store.GetAdminAsync();

        await store.ClearRefreshTokenAsync(8, current.RowVersion);

        var result = await store.GetAdminAsync();
        Assert.True(result.HasClientSecret);
        Assert.False(result.HasRefreshToken);
        Assert.Null(result.AccountEmail);
        Assert.Null(result.ConnectedAt);
        Assert.Equal("123.apps.googleusercontent.com", result.ClientId);
    }

    [Fact]
    public async Task SettingsStore_ClearRefreshToken_WithStaleVersion_PreservesNewConnection()
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        await store.UpdateAsync(ValidConfiguration("client-secret-value"), 7);
        await store.SaveRefreshTokenAsync("new-refresh-token", "new-owner@example.com", 7, string.Empty);

        await Assert.ThrowsAsync<GoogleDriveSettingsConcurrencyException>(() =>
            store.ClearRefreshTokenAsync(8, Convert.ToBase64String([1, 2, 3])));

        Assert.Equal("new-refresh-token", (await store.GetRuntimeAsync()).RefreshToken);
        Assert.Equal("new-owner@example.com", (await store.GetAdminAsync()).AccountEmail);
    }

    [Fact]
    public async Task SettingsStore_FirstClientAssignment_RemovesMigratedRefreshToken()
    {
        await using var db = CreateDb();
        var protection = new EphemeralDataProtectionProvider();
        db.GoogleDriveCredentials.Add(new NihomeBackend.Models.GoogleDriveCredential
        {
            Id = 1,
            ProtectedRefreshToken = protection.CreateProtector("Nicon.GoogleDrive.RefreshToken.v1")
                .Protect("legacy-refresh-token"),
        });
        await db.SaveChangesAsync();
        var store = new GoogleDriveSettingsStore(db, protection);

        var result = await store.UpdateAsync(ValidConfiguration("client-secret-value"), 7);

        Assert.False(result.HasRefreshToken);
        Assert.Empty((await store.GetRuntimeAsync()).RefreshToken);
    }

    [Fact]
    public async Task SettingsStore_ChangingFolderTopology_InvalidatesExistingBindings()
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        var current = await store.UpdateAsync(ValidConfiguration("client-secret-value"), 7);
        db.ProjectDriveFolders.Add(new NihomeBackend.Models.ProjectDriveFolder
        {
            OperationalProjectId = 42,
            Category = NihomeBackend.Models.ProjectDocumentCategory.DesignConcept,
            DriveFolderId = "old-folder",
        });
        await db.SaveChangesAsync();
        var update = ValidConfiguration();
        update.RowVersion = current.RowVersion;
        update.Enabled = false;
        current = await store.UpdateAsync(update, 8);
        update.RowVersion = current.RowVersion;
        update.RootFolderId = "0987654321root";

        await store.UpdateAsync(update, 8);

        Assert.Empty(db.ProjectDriveFolders);
    }

    [Fact]
    public async Task SettingsStore_FirstTopologyAssignment_InvalidatesMigratedBindings()
    {
        await using var db = CreateDb();
        db.GoogleDriveCredentials.Add(new NihomeBackend.Models.GoogleDriveCredential { Id = 1 });
        db.ProjectDriveFolders.Add(new NihomeBackend.Models.ProjectDriveFolder
        {
            OperationalProjectId = 42,
            Category = NihomeBackend.Models.ProjectDocumentCategory.DesignConcept,
            DriveFolderId = "legacy-folder",
        });
        await db.SaveChangesAsync();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());

        var configuration = ValidConfiguration("client-secret-value");
        configuration.Enabled = false;
        await store.UpdateAsync(configuration, 7);

        Assert.Empty(db.ProjectDriveFolders);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public async Task SettingsStore_TopologyChangeRequiresPausedAndDrainedWorkers(
        bool currentlyEnabled, bool requestedEnabled, bool processing)
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        var initial = ValidConfiguration("client-secret-value");
        initial.Enabled = currentlyEnabled;
        var current = await store.UpdateAsync(initial, 7);
        db.ProjectDriveFolders.Add(new NihomeBackend.Models.ProjectDriveFolder
        {
            OperationalProjectId = 42,
            Category = NihomeBackend.Models.ProjectDocumentCategory.DesignConcept,
            DriveFolderId = "existing-concept-folder",
        });
        if (processing) db.ProjectDocuments.Add(new NihomeBackend.Models.ProjectDocument
        {
            OperationalProjectId = 42,
            OriginalFileName = "NICON-Concept-R01.pdf",
            SyncStatus = NihomeBackend.Models.ProjectDocumentSyncStatus.Processing,
        });
        await db.SaveChangesAsync();
        var update = ValidConfiguration();
        update.Enabled = requestedEnabled;
        update.RootFolderId = "0987654321root";
        update.RowVersion = current.RowVersion;

        await Assert.ThrowsAsync<GoogleDriveSettingsValidationException>(() => store.UpdateAsync(update, 8));
        Assert.Equal(current.RootFolderId, (await store.GetAdminAsync()).RootFolderId);
        Assert.Equal(currentlyEnabled, (await store.GetAdminAsync()).Enabled);
        Assert.Equal("existing-concept-folder", (await db.ProjectDriveFolders.SingleAsync()).DriveFolderId);
    }

    [Theory]
    [InlineData("invalid-client", "https://example.com/api/site-settings/google-drive/oauth/callback", "1234567890root", 15)]
    [InlineData("123.apps.googleusercontent.com", "https://example.com/wrong", "1234567890root", 15)]
    [InlineData("123.apps.googleusercontent.com", "https://example.com/api/site-settings/google-drive/oauth/callback", "bad id", 15)]
    [InlineData("123.apps.googleusercontent.com", "https://example.com/api/site-settings/google-drive/oauth/callback", "1234567890root", 4)]
    public async Task SettingsStore_InvalidConfiguration_IsRejected(
        string clientId,
        string redirectUri,
        string rootFolderId,
        int pollIntervalSeconds)
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        var request = ValidConfiguration("client-secret-value");
        request.ClientId = clientId;
        request.OAuthRedirectUri = redirectUri;
        request.RootFolderId = rootFolderId;
        request.PollIntervalSeconds = pollIntervalSeconds;

        await Assert.ThrowsAsync<GoogleDriveSettingsValidationException>(() => store.UpdateAsync(request, 7));
        Assert.Empty(db.GoogleDriveCredentials);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(168, true)]
    [InlineData(0, false)]
    [InlineData(169, false)]
    public async Task SettingsStore_FileCheckInterval_IsStoredOnlyWithinItsRange(int hours, bool accepted)
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        var request = ValidConfiguration("client-secret-value");
        request.FileCheckIntervalHours = hours;

        if (!accepted)
        {
            await Assert.ThrowsAsync<GoogleDriveSettingsValidationException>(() => store.UpdateAsync(request, 7));
            Assert.Empty(db.GoogleDriveCredentials);
            return;
        }
        await store.UpdateAsync(request, 7);

        Assert.Equal(hours, (await store.GetRuntimeAsync()).FileCheckIntervalHours);
        Assert.Equal(hours, (await store.GetAdminAsync()).FileCheckIntervalHours);
    }

    [Fact]
    public async Task SettingsStore_PathAlreadyUsedByAnotherFolder_IsRejected()
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        var request = ValidConfiguration("client-secret-value");
        // Finance already uses 07_TaiChinh; two categories cannot share one Drive folder.
        request.Folders.Procurement = "07_TaiChinh";

        await Assert.ThrowsAsync<GoogleDriveSettingsValidationException>(() => store.UpdateAsync(request, 7));
        Assert.Empty(db.GoogleDriveCredentials);
    }

    [Fact]
    public async Task SettingsStore_EveryTreeFolderCanBeRenamed()
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        var request = ValidConfiguration("client-secret-value");
        var paths = typeof(GoogleDriveFolderOptions).GetProperties()
            .Where(property => property.PropertyType == typeof(string) && property.CanWrite).ToList();
        foreach (var property in paths) property.SetValue(request.Folders, $"NICON_{property.Name}");

        await store.UpdateAsync(request, 7);
        var saved = (await store.GetRuntimeAsync()).Folders;

        Assert.Equal(Enum.GetValues<ProjectDocumentCategory>().Length - 1, paths.Count);
        foreach (var category in Enum.GetValues<ProjectDocumentCategory>().Skip(1))
            Assert.StartsWith("NICON_", saved.For(category));
    }

    [Fact]
    public async Task SettingsStore_NullString_IsRejectedAsValidationError()
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        var request = ValidConfiguration("client-secret-value");
        request.ClientId = null!;

        await Assert.ThrowsAsync<GoogleDriveSettingsValidationException>(() => store.UpdateAsync(request, 7));
        Assert.Empty(db.GoogleDriveCredentials);
    }

    [Fact]
    public async Task SettingsStore_StaleRowVersion_IsRejectedWithoutChangingData()
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        await store.UpdateAsync(ValidConfiguration("client-secret-value"), 7);
        var update = ValidConfiguration();
        update.RowVersion = Convert.ToBase64String([1, 2, 3]);
        update.ApplicationName = "Stale change";

        await Assert.ThrowsAsync<GoogleDriveSettingsConcurrencyException>(() => store.UpdateAsync(update, 8));
        Assert.Equal("Nicon Google Drive Integration", (await store.GetRuntimeAsync()).ApplicationName);
    }

    [Fact]
    public async Task CreateAuthorizationRequest_UsesOfflineConsentStateAndPkce()
    {
        var service = CreateOAuthService(new GoogleDriveOptions
        {
            Enabled = true,
            ClientId = "client-id",
            ClientSecret = "client-secret",
            OAuthRedirectUri = "https://example.com/api/site-settings/google-drive/oauth/callback",
        });

        var response = await service.CreateAuthorizationRequestAsync(12);

        Assert.StartsWith("https://accounts.google.com/o/oauth2/v2/auth?", response.AuthorizationUrl);
        Assert.Contains("access_type=offline", response.AuthorizationUrl);
        Assert.Contains("prompt=consent%20select_account", response.AuthorizationUrl);
        Assert.Contains("code_challenge_method=S256", response.AuthorizationUrl);
        Assert.Contains("code_challenge=", response.AuthorizationUrl);
        Assert.Contains("state=", response.AuthorizationUrl);
        Assert.DoesNotContain("client-secret", response.AuthorizationUrl);
    }

    [Fact]
    public async Task DisconnectAsync_RevokesProviderTokenAndClearsStoredCredential()
    {
        var operations = new List<string>();
        var options = new GoogleDriveOptions
        {
            RefreshToken = "stored-refresh-token",
            ConfigurationVersion = "current-version",
        };
        var settings = new Mock<IGoogleDriveSettingsStore>();
        settings.Setup(store => store.GetRuntimeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(options);
        settings.Setup(store => store.ClearRefreshTokenAsync(
                It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback(() => operations.Add("clear"));
        var clients = new Mock<IHttpClientFactory>();
        clients.Setup(factory => factory.CreateClient(It.IsAny<string>()))
            .Returns(new HttpClient(new OAuthHttpHandler(onRevoke: _ => operations.Add("revoke"))));
        var service = new GoogleDriveOAuthService(
            new EphemeralDataProtectionProvider(), settings.Object, clients.Object,
            Mock.Of<IGoogleDriveAdapter>(), Mock.Of<IPermissionService>(),
            NullLogger<GoogleDriveOAuthService>.Instance);

        var result = await service.DisconnectAsync(12);

        Assert.True(result.HadStoredCredential);
        Assert.True(result.ProviderRevoked);
        settings.Verify(store => store.ClearRefreshTokenAsync(
            12, "current-version", It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(["clear", "revoke"], operations);
    }

    [Fact]
    public async Task DisconnectAsync_WhenCredentialChanged_DoesNotRevokeNewerCredential()
    {
        var options = new GoogleDriveOptions
        {
            RefreshToken = "stored-refresh-token",
            ConfigurationVersion = "stale-version",
        };
        var settings = new Mock<IGoogleDriveSettingsStore>();
        settings.Setup(store => store.GetRuntimeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(options);
        settings.Setup(store => store.ClearRefreshTokenAsync(
                12, "stale-version", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new GoogleDriveSettingsConcurrencyException());
        var clients = new Mock<IHttpClientFactory>();
        var service = new GoogleDriveOAuthService(
            new EphemeralDataProtectionProvider(), settings.Object, clients.Object,
            Mock.Of<IGoogleDriveAdapter>(), Mock.Of<IPermissionService>(),
            NullLogger<GoogleDriveOAuthService>.Instance);

        await Assert.ThrowsAsync<GoogleDriveSettingsConcurrencyException>(() => service.DisconnectAsync(12));

        clients.Verify(factory => factory.CreateClient(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task DisconnectAsync_WhenProviderRevocationFails_StillClearsStoredCredential()
    {
        var options = new GoogleDriveOptions
        {
            RefreshToken = "stored-refresh-token",
            ConfigurationVersion = "current-version",
        };
        var settings = new Mock<IGoogleDriveSettingsStore>();
        settings.Setup(store => store.GetRuntimeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(options);
        var clients = new Mock<IHttpClientFactory>();
        clients.Setup(factory => factory.CreateClient(It.IsAny<string>()))
            .Returns(new HttpClient(new OAuthHttpHandler(revokeSucceeds: false)));
        var service = new GoogleDriveOAuthService(
            new EphemeralDataProtectionProvider(), settings.Object, clients.Object,
            Mock.Of<IGoogleDriveAdapter>(), Mock.Of<IPermissionService>(),
            NullLogger<GoogleDriveOAuthService>.Instance);

        var result = await service.DisconnectAsync(12);

        Assert.True(result.HadStoredCredential);
        Assert.False(result.ProviderRevoked);
        settings.Verify(store => store.ClearRefreshTokenAsync(
            12, "current-version", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DisconnectAsync_WhenProviderRevocationTimesOut_ReturnsDisconnectedWarning()
    {
        var options = new GoogleDriveOptions
        {
            RefreshToken = "stored-refresh-token",
            ConfigurationVersion = "current-version",
        };
        var settings = new Mock<IGoogleDriveSettingsStore>();
        settings.Setup(store => store.GetRuntimeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(options);
        var clients = new Mock<IHttpClientFactory>();
        clients.Setup(factory => factory.CreateClient(It.IsAny<string>()))
            .Returns(new HttpClient(new OAuthHttpHandler(revokeTimesOut: true)));
        var service = new GoogleDriveOAuthService(
            new EphemeralDataProtectionProvider(), settings.Object, clients.Object,
            Mock.Of<IGoogleDriveAdapter>(), Mock.Of<IPermissionService>(),
            NullLogger<GoogleDriveOAuthService>.Instance);

        var result = await service.DisconnectAsync(12);

        Assert.True(result.HadStoredCredential);
        Assert.False(result.ProviderRevoked);
        settings.Verify(store => store.ClearRefreshTokenAsync(
            12, "current-version", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DisconnectAsync_WithoutStoredCredential_IsSuccessfulNoOp()
    {
        var settings = new Mock<IGoogleDriveSettingsStore>();
        settings.Setup(store => store.GetRuntimeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GoogleDriveOptions());
        var clients = new Mock<IHttpClientFactory>();
        var service = new GoogleDriveOAuthService(
            new EphemeralDataProtectionProvider(), settings.Object, clients.Object,
            Mock.Of<IGoogleDriveAdapter>(), Mock.Of<IPermissionService>(),
            NullLogger<GoogleDriveOAuthService>.Instance);

        var result = await service.DisconnectAsync(12);

        Assert.False(result.HadStoredCredential);
        Assert.False(result.ProviderRevoked);
        clients.Verify(factory => factory.CreateClient(It.IsAny<string>()), Times.Never);
        settings.Verify(store => store.ClearRefreshTokenAsync(
            It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CompleteAsync_ConfigurationChangedBeforeExchange_ReturnsConfigurationChanged()
    {
        var initial = new GoogleDriveOptions
        {
            Enabled = true,
            ClientId = "123.apps.googleusercontent.com",
            ClientSecret = "client-secret",
            OAuthRedirectUri = "https://example.com/api/site-settings/google-drive/oauth/callback",
            ConfigurationVersion = "version-one",
        };
        var changed = new GoogleDriveOptions
        {
            Enabled = true,
            ClientId = initial.ClientId,
            ClientSecret = initial.ClientSecret,
            OAuthRedirectUri = initial.OAuthRedirectUri,
            ConfigurationVersion = "version-two",
        };
        var settings = new Mock<IGoogleDriveSettingsStore>();
        settings.SetupSequence(store => store.GetRuntimeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(initial)
            .ReturnsAsync(changed);
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(service => service.HasAsync(12, "system.settings.manage", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var clients = new Mock<IHttpClientFactory>();
        var service = new GoogleDriveOAuthService(
            new EphemeralDataProtectionProvider(),
            settings.Object,
            clients.Object,
            Mock.Of<IGoogleDriveAdapter>(),
            permissions.Object,
            NullLogger<GoogleDriveOAuthService>.Instance);
        var start = await service.CreateAuthorizationRequestAsync(12);
        var state = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(
            new Uri(start.AuthorizationUrl).Query)["state"].ToString();

        var result = await service.CompleteAsync("authorization-code", state, null);

        Assert.Equal(GoogleDriveOAuthResult.ConfigurationChanged, result);
        clients.Verify(factory => factory.CreateClient(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void IsInvalidGrant_RecognizesNestedOAuthFailure()
    {
        var exception = new InvalidOperationException(
            "outer",
            new Exception("Error: invalid_grant; token expired or revoked"));

        Assert.True(GoogleDriveAuthenticationErrors.IsInvalidGrant(exception));
        Assert.False(GoogleDriveAuthenticationErrors.IsInvalidGrant(new Exception("network timeout")));
    }

    [Fact]
    public async Task CompleteAsync_WhenInitiatingUserLostPermission_RejectsBeforeTokenExchange()
    {
        var options = new GoogleDriveOptions
        {
            Enabled = true,
            ClientId = "client-id",
            ClientSecret = "client-secret",
            OAuthRedirectUri = "https://example.com/api/site-settings/google-drive/oauth/callback",
        };
        var service = CreateOAuthService(options);
        var start = await service.CreateAuthorizationRequestAsync(12);
        var state = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(
            new Uri(start.AuthorizationUrl).Query)["state"].ToString();

        var result = await service.CompleteAsync("authorization-code", state, null);

        Assert.Equal(GoogleDriveOAuthResult.AuthorizationExpired, result);
    }

    [Fact]
    public async Task CompleteAsync_ProviderErrorWithInvalidState_IsRejectedAsInvalidState()
    {
        var service = CreateOAuthService(new GoogleDriveOptions
        {
            Enabled = true,
            ClientId = "client-id",
            ClientSecret = "client-secret",
            OAuthRedirectUri = "https://example.com/api/site-settings/google-drive/oauth/callback",
        });

        var result = await service.CompleteAsync(null, "forged-state", "access_denied");

        Assert.Equal(GoogleDriveOAuthResult.InvalidState, result);
    }

    [Fact]
    public async Task CompleteAsync_ValidCode_PersistsRefreshTokenForInitiatingUser()
    {
        var options = new GoogleDriveOptions
        {
            Enabled = true,
            ClientId = "client-id",
            ClientSecret = "client-secret",
            OAuthRedirectUri = "https://example.com/api/site-settings/google-drive/oauth/callback",
            RootFolderId = "root-folder",
        };
        var dataProtection = new EphemeralDataProtectionProvider();
        var settingsStore = new Mock<IGoogleDriveSettingsStore>();
        settingsStore.Setup(store => store.GetRuntimeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(options);
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(service => service.HasAsync(12, "system.settings.manage", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var client = new HttpClient(new OAuthHttpHandler());
        var httpClientFactory = new Mock<IHttpClientFactory>();
        httpClientFactory.Setup(factory => factory.CreateClient(It.IsAny<string>())).Returns(client);
        var service = new GoogleDriveOAuthService(
            dataProtection,
            settingsStore.Object,
            httpClientFactory.Object,
            Mock.Of<IGoogleDriveAdapter>(),
            permissions.Object,
            NullLogger<GoogleDriveOAuthService>.Instance);
        var start = await service.CreateAuthorizationRequestAsync(12);
        var state = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(
            new Uri(start.AuthorizationUrl).Query)["state"].ToString();

        var result = await service.CompleteAsync("authorization-code", state, null);

        Assert.Equal(GoogleDriveOAuthResult.Success, result);
        settingsStore.Verify(store => store.SaveRefreshTokenAsync(
            "new-refresh-token", "owner@example.com", 12, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CompleteAsync_CandidateCannotManageRoot_DoesNotReplaceCredential()
    {
        var options = new GoogleDriveOptions
        {
            Enabled = true,
            ClientId = "client-id",
            ClientSecret = "client-secret",
            OAuthRedirectUri = "https://example.com/api/site-settings/google-drive/oauth/callback",
            RootFolderId = "root-folder",
        };
        var dataProtection = new EphemeralDataProtectionProvider();
        var settingsStore = new Mock<IGoogleDriveSettingsStore>();
        settingsStore.Setup(store => store.GetRuntimeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(options);
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(service => service.HasAsync(12, "system.settings.manage", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var httpClientFactory = new Mock<IHttpClientFactory>();
        httpClientFactory.Setup(factory => factory.CreateClient(It.IsAny<string>()))
            .Returns(new HttpClient(new OAuthHttpHandler(canManageRoot: false)));
        var service = new GoogleDriveOAuthService(
            dataProtection,
            settingsStore.Object,
            httpClientFactory.Object,
            Mock.Of<IGoogleDriveAdapter>(),
            permissions.Object,
            NullLogger<GoogleDriveOAuthService>.Instance);
        var start = await service.CreateAuthorizationRequestAsync(12);
        var state = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(
            new Uri(start.AuthorizationUrl).Query)["state"].ToString();

        var result = await service.CompleteAsync("authorization-code", state, null);

        Assert.Equal(GoogleDriveOAuthResult.RootValidationFailed, result);
        settingsStore.Verify(store => store.SaveRefreshTokenAsync(
            It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetStatusAsync_ReconnectException_ReturnsReconnectRequiredWithoutSecrets()
    {
        var options = new GoogleDriveOptions
        {
            Enabled = true,
            ClientId = "client-id",
            ClientSecret = "client-secret",
            OAuthRedirectUri = "https://example.com/api/site-settings/google-drive/oauth/callback",
        };
        var settingsStore = new Mock<IGoogleDriveSettingsStore>();
        settingsStore.Setup(store => store.GetRuntimeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(options);
        settingsStore.Setup(store => store.GetAdminAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GoogleDriveAdminConfigurationResponse(
                true, options.ClientId, true, true, options.OAuthRedirectUri,
                options.FrontendReturnUrl, options.RootFolderId, options.InstanceId,
                options.ApplicationName, options.Folders, true, false, true, 15, 6, false,
                "owner@example.com", DateTime.UtcNow, "row-version"));
        var drive = new Mock<IGoogleDriveAdapter>();
        drive.Setup(adapter => adapter.CheckConnectionAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new GoogleDriveReconnectRequiredException("revoked"));
        var service = new GoogleDriveOAuthService(
            new EphemeralDataProtectionProvider(),
            settingsStore.Object,
            Mock.Of<IHttpClientFactory>(),
            drive.Object,
            Mock.Of<IPermissionService>(),
            NullLogger<GoogleDriveOAuthService>.Instance);

        var status = await service.GetStatusAsync();

        Assert.Equal("ReconnectRequired", status.Status);
        Assert.Equal("owner@example.com", status.AccountEmail);
        Assert.DoesNotContain("client-secret", status.Error ?? string.Empty);
    }

    [Fact]
    public async Task GetStatusAsync_UndecryptableCredential_ReturnsReconnectRequired()
    {
        var options = new GoogleDriveOptions
        {
            Enabled = true,
            ClientId = "123.apps.googleusercontent.com",
            OAuthRedirectUri = "https://nicon.example/api/site-settings/google-drive/oauth/callback",
            RootFolderId = "1234567890root",
            InstanceId = "nicon-audit",
        };
        var settings = new Mock<IGoogleDriveSettingsStore>();
        settings.Setup(store => store.GetAdminAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GoogleDriveAdminConfigurationResponse(
                true, options.ClientId, true, true, options.OAuthRedirectUri,
                options.FrontendReturnUrl, options.RootFolderId, options.InstanceId,
                options.ApplicationName, options.Folders, true, false, true, 15, 6, false,
                "drive-audit@example.com", DateTime.UtcNow, "row-version"));
        settings.Setup(store => store.GetRuntimeAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new GoogleDriveReconnectRequiredException(
                "Cannot decrypt stored credential: synthetic-secret-not-for-response"));
        var drive = new Mock<IGoogleDriveAdapter>();
        var service = new GoogleDriveOAuthService(
            new EphemeralDataProtectionProvider(), settings.Object,
            Mock.Of<IHttpClientFactory>(), drive.Object,
            Mock.Of<IPermissionService>(), NullLogger<GoogleDriveOAuthService>.Instance);

        // Status must remain an actionable sanitized health response even when
        // the stored ciphertext cannot be read with the current key ring.
        var status = await service.GetStatusAsync();

        Assert.Equal("ReconnectRequired", status.Status);
        Assert.Equal("drive-audit@example.com", status.AccountEmail);
        Assert.True(status.HasStoredCredential);
        Assert.DoesNotContain("synthetic-secret-not-for-response", status.Error ?? string.Empty);
        drive.Verify(adapter => adapter.CheckConnectionAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SettingsStore_DisabledConfiguration_RejectsExternalFrontendReturnUrl()
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        var request = ValidConfiguration("synthetic-client-secret");
        request.Enabled = false;
        request.FrontendReturnUrl = "https://external.example/phishing";

        // Disabled draft is still read by the anonymous OAuth callback's
        // result redirect, so the internal-only rule must apply while disabled.
        await Assert.ThrowsAsync<GoogleDriveSettingsValidationException>(() =>
            store.UpdateAsync(request, 7));
        Assert.Empty(await db.GoogleDriveCredentials.ToListAsync());
    }

    [Theory]
    [InlineData("https://external.example/phishing")]
    [InlineData("//external.example/phishing")]
    [InlineData("/admin/\\external.example")]
    [InlineData("/admin/settings\r\nLocation: https://external.example")]
    [InlineData("")]
    public async Task CallbackResult_LegacyInvalidReturnUrl_UsesSafeAdminFallback(string returnUrl)
    {
        await using var db = CreateDb();
        db.GoogleDriveCredentials.Add(new NihomeBackend.Models.GoogleDriveCredential
        {
            Id = 1,
            Enabled = false,
            FrontendReturnUrl = returnUrl,
            // Redirect must work without trying to decrypt a legacy token.
            ProtectedRefreshToken = "unreadable-old-key-ring-value",
        });
        await db.SaveChangesAsync();
        var service = new GoogleDriveOAuthService(new EphemeralDataProtectionProvider(),
            new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider()),
            Mock.Of<IHttpClientFactory>(), Mock.Of<IGoogleDriveAdapter>(),
            Mock.Of<IPermissionService>(), NullLogger<GoogleDriveOAuthService>.Instance);

        var redirect = await service.BuildFrontendResultUrlAsync(GoogleDriveOAuthResult.InvalidState);

        Assert.Equal("/admin/settings?tab=drive&driveOAuth=invalid_state", redirect);
    }

    [Fact]
    public async Task CallbackResult_ValidInternalReturnUrl_PreservesQuery()
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        var request = ValidConfiguration("test-client-secret");
        request.Enabled = false;
        request.FrontendReturnUrl = "/admin/settings?tab=drive&view=configuration";
        await store.UpdateAsync(request, 7);
        var service = new GoogleDriveOAuthService(new EphemeralDataProtectionProvider(), store,
            Mock.Of<IHttpClientFactory>(), Mock.Of<IGoogleDriveAdapter>(),
            Mock.Of<IPermissionService>(), NullLogger<GoogleDriveOAuthService>.Instance);

        var redirect = await service.BuildFrontendResultUrlAsync(GoogleDriveOAuthResult.Success);

        Assert.Equal("/admin/settings?tab=drive&view=configuration&driveOAuth=success", redirect);
    }

    // Production ran with an in-memory key ring, so every restart lost the keys
    // that encrypted the saved Client Secret and refresh token.
    private static async Task<AppDbContext> ConfigurationSavedUnderLostKeysAsync()
    {
        var db = CreateDb();
        var before = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        await before.UpdateAsync(ValidConfiguration("client-secret-value"), 7);
        var version = (await before.GetAdminAsync()).RowVersion;
        await before.SaveRefreshTokenAsync("refresh-token-value", "drive@example.com", 7, version);
        return db;
    }

    private static GoogleDriveOAuthService OAuthServiceAfterRestart(
        AppDbContext db, Mock<IHttpClientFactory> clients, IDataProtectionProvider? keys = null) => new(
        new EphemeralDataProtectionProvider(),
        new GoogleDriveSettingsStore(db, keys ?? new EphemeralDataProtectionProvider()),
        clients.Object,
        Mock.Of<IGoogleDriveAdapter>(),
        Mock.Of<IPermissionService>(),
        NullLogger<GoogleDriveOAuthService>.Instance);

    [Fact]
    public async Task DisconnectAsync_WhenStoredTokenCannotBeDecrypted_StillClearsTheConnection()
    {
        await using var db = await ConfigurationSavedUnderLostKeysAsync();
        var clients = new Mock<IHttpClientFactory>();

        var result = await OAuthServiceAfterRestart(db, clients).DisconnectAsync(12);

        Assert.True(result.HadStoredCredential);
        Assert.False(result.ProviderRevoked);
        var stored = await db.GoogleDriveCredentials.AsNoTracking().SingleAsync();
        Assert.Null(stored.ProtectedRefreshToken);
        Assert.Null(stored.AccountEmail);
        // An unreadable token cannot be revoked at Google.
        clients.Verify(factory => factory.CreateClient(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task GetStatusAsync_WhenSecretsCannotBeDecrypted_AsksToReenterTheClientSecret()
    {
        await using var db = await ConfigurationSavedUnderLostKeysAsync();

        var status = await OAuthServiceAfterRestart(db, new Mock<IHttpClientFactory>()).GetStatusAsync();

        Assert.Equal("ReconnectRequired", status.Status);
        Assert.Contains("Client Secret", status.Error);
        Assert.Contains("Lưu cấu hình", status.Error);
    }

    [Fact]
    public async Task ReenteringTheClientSecretAfterKeyLoss_AllowsConnectingAgain()
    {
        await using var db = await ConfigurationSavedUnderLostKeysAsync();
        var keysAfterRestart = new EphemeralDataProtectionProvider();
        var restarted = new GoogleDriveSettingsStore(db, keysAfterRestart);
        var request = ValidConfiguration("client-secret-value");
        request.RowVersion = (await restarted.GetAdminAsync()).RowVersion;
        await restarted.UpdateAsync(request, 7);

        var start = await OAuthServiceAfterRestart(db, new Mock<IHttpClientFactory>(), keysAfterRestart)
            .CreateAuthorizationRequestAsync(12);

        Assert.StartsWith("https://accounts.google.com/o/oauth2/v2/auth?", start.AuthorizationUrl);
    }

    [Fact]
    public async Task Switching_to_another_account_revokes_the_old_token_only_after_success()
    {
        var operations = new List<string>();
        var (service, state) = await ConnectedServiceAsync("previous@example.com", operations);

        var result = await service.CompleteAsync("authorization-code", state, null);

        Assert.Equal(GoogleDriveOAuthResult.Success, result);
        Assert.Equal(["save", "revoke token=old-refresh-token"], operations);
    }

    [Fact]
    public async Task Switch_that_cannot_be_saved_revokes_nothing()
    {
        var operations = new List<string>();
        var (service, state) = await ConnectedServiceAsync("previous@example.com", operations,
            saveFailure: new GoogleDriveSettingsConcurrencyException());

        var result = await service.CompleteAsync("authorization-code", state, null);

        Assert.Equal(GoogleDriveOAuthResult.ConfigurationChanged, result);
        Assert.Equal(["save"], operations);
    }

    [Theory]
    [InlineData("OWNER@example.com")]
    [InlineData(null)]
    public async Task Reconnecting_the_same_account_does_not_revoke(string? storedEmail)
    {
        var operations = new List<string>();
        var (service, state) = await ConnectedServiceAsync(storedEmail, operations);

        var result = await service.CompleteAsync("authorization-code", state, null);

        Assert.Equal(GoogleDriveOAuthResult.Success, result);
        Assert.Equal(["save"], operations);
    }

    [Fact]
    public async Task Failed_root_check_keeps_the_current_token_and_revokes_nothing()
    {
        var operations = new List<string>();
        var (service, state) = await ConnectedServiceAsync("previous@example.com", operations, canManageRoot: false);

        var result = await service.CompleteAsync("authorization-code", state, null);

        Assert.Equal(GoogleDriveOAuthResult.RootValidationFailed, result);
        Assert.Empty(operations);
    }

    // A connected installation about to complete a new sign-in as owner@example.com.
    private static async Task<(GoogleDriveOAuthService Service, string State)> ConnectedServiceAsync(
        string? storedEmail, List<string> operations, bool canManageRoot = true, Exception? saveFailure = null)
    {
        var options = new GoogleDriveOptions
        {
            Enabled = true,
            ClientId = "client-id",
            ClientSecret = "client-secret",
            RefreshToken = "old-refresh-token",
            OAuthRedirectUri = "https://example.com/api/site-settings/google-drive/oauth/callback",
            RootFolderId = "root-folder",
        };
        var settings = new Mock<IGoogleDriveSettingsStore>(MockBehavior.Strict);
        settings.Setup(store => store.GetRuntimeAsync(It.IsAny<CancellationToken>())).ReturnsAsync(options);
        settings.Setup(store => store.GetAdminAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AdminMetadata(options, storedEmail));
        settings.Setup(store => store.SaveRefreshTokenAsync("new-refresh-token", "owner@example.com", 12,
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback(() => operations.Add("save"))
            .Returns(saveFailure is null ? Task.CompletedTask : Task.FromException(saveFailure));
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(service => service.HasAsync(12, "system.settings.manage", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var clients = new Mock<IHttpClientFactory>();
        clients.Setup(factory => factory.CreateClient(It.IsAny<string>()))
            .Returns(() => new HttpClient(new OAuthHttpHandler(
                canManageRoot, onRevoke: body => operations.Add($"revoke {body}"))));
        var service = new GoogleDriveOAuthService(
            new EphemeralDataProtectionProvider(), settings.Object, clients.Object,
            Mock.Of<IGoogleDriveAdapter>(), permissions.Object, NullLogger<GoogleDriveOAuthService>.Instance);
        var start = await service.CreateAuthorizationRequestAsync(12);
        var state = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(
            new Uri(start.AuthorizationUrl).Query)["state"].ToString();
        return (service, state);
    }

    private static GoogleDriveAdminConfigurationResponse AdminMetadata(GoogleDriveOptions options, string? email) =>
        new(true, options.ClientId, true, true, options.OAuthRedirectUri,
            options.FrontendReturnUrl, options.RootFolderId, options.InstanceId,
            options.ApplicationName, options.Folders, true, false, true, 15, 6, false,
            email, DateTime.UtcNow, "row-version");

    public static TheoryData<Exception, string, string> StatusFailures() => new()
    {
        { OAuthFailure("invalid_grant"), "ReconnectRequired", "Hãy kết nối lại" },
        { OAuthFailure("admin_policy_enforced"), "ReconnectRequired", "Hãy kết nối lại" },
        { ApiFailure(HttpStatusCode.Unauthorized), "ReconnectRequired", "Hãy kết nối lại" },
        { OAuthFailure("invalid_client"), "ConfigurationError", "Client ID, Client Secret" },
        { OAuthFailure("unauthorized_client"), "ConfigurationError", "Client ID, Client Secret" },
        // Drive API disabled or a missing scope: it never fixes itself.
        { ApiFailure(HttpStatusCode.Forbidden), "ConfigurationError", "bật Drive API" },
        { new InvalidOperationException("unexpected"), "ConfigurationError", "bật Drive API" },
        { ApiFailure(HttpStatusCode.NotFound), "InvalidRoot", "RootFolderId" },
        {
            new TaskCanceledException("timeout"), "Unavailable",
            "Google Drive tạm thời không phản hồi. Hệ thống tự thử lại, không cần kết nối lại."
        },
        { ApiFailure(HttpStatusCode.ServiceUnavailable), "Unavailable", "tạm thời không phản hồi" },
    };

    private static Google.GoogleApiException ApiFailure(HttpStatusCode status) =>
        new("Drive", "request failed") { HttpStatusCode = status };

    [Theory]
    [MemberData(nameof(StatusFailures))]
    public async Task GetStatusAsync_SaysWhoMustAct(Exception failure, string expectedStatus, string expectedError)
    {
        var options = new GoogleDriveOptions { Enabled = true, ClientId = "client-id" };
        var settings = new Mock<IGoogleDriveSettingsStore>();
        settings.Setup(store => store.GetRuntimeAsync(It.IsAny<CancellationToken>())).ReturnsAsync(options);
        settings.Setup(store => store.GetAdminAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AdminMetadata(options, "owner@example.com"));
        var drive = new Mock<IGoogleDriveAdapter>();
        drive.Setup(adapter => adapter.CheckConnectionAsync(It.IsAny<CancellationToken>())).ThrowsAsync(failure);
        var service = new GoogleDriveOAuthService(
            new EphemeralDataProtectionProvider(), settings.Object, Mock.Of<IHttpClientFactory>(), drive.Object,
            Mock.Of<IPermissionService>(), NullLogger<GoogleDriveOAuthService>.Instance);

        var status = await service.GetStatusAsync();

        Assert.Equal(expectedStatus, status.Status);
        Assert.Contains(expectedError, status.Error);
    }

    private static Google.Apis.Auth.OAuth2.Responses.TokenResponseException OAuthFailure(string error) =>
        new(new Google.Apis.Auth.OAuth2.Responses.TokenErrorResponse { Error = error }, HttpStatusCode.BadRequest);

    [Fact]
    public async Task Successful_connect_requeues_failed_documents()
    {
        await using var db = CreateDb();
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        await store.UpdateAsync(ValidConfiguration("client-secret-value"), 7);
        db.ProjectDocuments.AddRange(StrandedDocument("NICON-IFC-R02.pdf", ProjectDocumentSyncStatus.Failed),
            StrandedDocument("NICON-conflict.pdf", ProjectDocumentSyncStatus.Conflict));
        await db.SaveChangesAsync();

        await store.SaveRefreshTokenAsync("refresh-token-value", "owner@example.com", 7, string.Empty);

        var documents = await db.ProjectDocuments.AsNoTracking().OrderBy(item => item.Id).ToListAsync();
        Assert.Equal(ProjectDocumentSyncStatus.Pending, documents[0].SyncStatus);
        Assert.Equal(0, documents[0].SyncAttemptCount);
        Assert.Null(documents[0].NextSyncAttemptAt);
        Assert.Null(documents[0].SyncError);
        Assert.Equal(ProjectDocumentSyncStatus.Conflict, documents[1].SyncStatus);
        Assert.Equal(3, documents[1].SyncAttemptCount);
    }

    public static TheoryData<Exception> RequeueFailures() => new()
    {
        new DbUpdateConcurrencyException("document changed by the sync worker"),
        new DbUpdateException("database unavailable"),
        new TaskCanceledException("database timeout"),
    };

    [Theory]
    [MemberData(nameof(RequeueFailures))]
    public async Task Requeue_error_does_not_fail_the_connect(Exception failure)
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(new FailOnDocumentSave(failure))
            .Options);
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        await store.UpdateAsync(ValidConfiguration("client-secret-value"), 7);
        db.ProjectDocuments.Add(StrandedDocument("NICON-IFC-R02.pdf", ProjectDocumentSyncStatus.Failed));
        await db.SaveChangesAsync();

        await store.SaveRefreshTokenAsync("refresh-token-value", "owner@example.com", 7, string.Empty);

        Assert.Equal("refresh-token-value", (await store.GetRuntimeAsync()).RefreshToken);
        Assert.Equal(ProjectDocumentSyncStatus.Failed,
            (await db.ProjectDocuments.AsNoTracking().SingleAsync()).SyncStatus);
        // Nothing half-applied may ride along with a later save on the same request.
        Assert.DoesNotContain(db.ChangeTracker.Entries(), entry => entry.State == EntityState.Modified);
    }

    [Fact]
    public async Task Callback_cancelled_after_the_token_is_saved_still_requeues_and_succeeds()
    {
        using var request = new CancellationTokenSource();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(new CancelAfterTokenSave(request))
            .Options);
        var store = new GoogleDriveSettingsStore(db, new EphemeralDataProtectionProvider());
        await store.UpdateAsync(ValidConfiguration("client-secret-value"), 7);
        db.ProjectDocuments.Add(StrandedDocument("NICON-IFC-R02.pdf", ProjectDocumentSyncStatus.Failed));
        await db.SaveChangesAsync();

        await store.SaveRefreshTokenAsync("refresh-token-value", "owner@example.com", 7, string.Empty, request.Token);

        Assert.True(request.IsCancellationRequested);
        Assert.Equal(ProjectDocumentSyncStatus.Pending,
            (await db.ProjectDocuments.AsNoTracking().SingleAsync()).SyncStatus);
    }

    private static ProjectDocument StrandedDocument(string fileName, ProjectDocumentSyncStatus status) => new()
    {
        OperationalProjectId = 42,
        OriginalFileName = fileName,
        SyncStatus = status,
        SyncAttemptCount = 3,
        SyncError = "Không thể đồng bộ Google Drive.",
        NextSyncAttemptAt = DateTime.UtcNow.AddHours(1),
    };

    private sealed class CancelAfterTokenSave(CancellationTokenSource request) : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<GoogleDriveCredential>()
                .Any(entry => entry.Entity.ProtectedRefreshToken is not null))
                request.Cancel();
            return ValueTask.FromResult(result);
        }
    }

    private sealed class FailOnDocumentSave(Exception failure) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            eventData.Context!.ChangeTracker.Entries<ProjectDocument>().Any(entry => entry.State == EntityState.Modified)
                ? throw failure
                : ValueTask.FromResult(result);
    }

    private static AppDbContext CreateDb() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .Options);

    private static GoogleDriveOAuthService CreateOAuthService(GoogleDriveOptions options)
    {
        var settings = new Mock<IGoogleDriveSettingsStore>();
        settings.Setup(store => store.GetRuntimeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(options);
        return new GoogleDriveOAuthService(
            new EphemeralDataProtectionProvider(),
            settings.Object,
            Mock.Of<IHttpClientFactory>(),
            Mock.Of<IGoogleDriveAdapter>(),
            Mock.Of<IPermissionService>(),
            NullLogger<GoogleDriveOAuthService>.Instance);
    }

    private static UpdateGoogleDriveConfigurationRequest ValidConfiguration(string? clientSecret = null) => new()
    {
        Enabled = true,
        ClientId = "123.apps.googleusercontent.com",
        ClientSecret = clientSecret,
        OAuthRedirectUri = "https://example.com/api/site-settings/google-drive/oauth/callback",
        FrontendReturnUrl = "/admin/settings?tab=drive",
        RootFolderId = "1234567890root",
        InstanceId = "nicon-test",
        ApplicationName = "Nicon Google Drive Integration",
        Folders = new GoogleDriveFolderOptions(),
        SupportsAllDrives = true,
        PollIntervalSeconds = 15,
    };

    private sealed class OAuthHttpHandler(
        bool canManageRoot = true,
        bool revokeSucceeds = true,
        bool revokeTimesOut = false,
        Action<string>? onRevoke = null) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var isTokenRequest = request.RequestUri?.AbsolutePath.EndsWith("/token", StringComparison.Ordinal) == true;
            var isRootRequest = request.RequestUri?.AbsolutePath.Contains("/drive/v3/files/", StringComparison.Ordinal) == true;
            var isRevokeRequest = request.RequestUri?.AbsolutePath.EndsWith("/revoke", StringComparison.Ordinal) == true;
            if (isRevokeRequest) onRevoke?.Invoke(request.Content!.ReadAsStringAsync(cancellationToken).Result);
            if (isRevokeRequest && revokeTimesOut)
                return Task.FromException<HttpResponseMessage>(new TaskCanceledException("Provider timeout."));
            var status = isRootRequest && !canManageRoot || isRevokeRequest && !revokeSucceeds
                ? HttpStatusCode.Forbidden
                : HttpStatusCode.OK;
            var json = isTokenRequest
                ? "{\"access_token\":\"access-token\",\"refresh_token\":\"new-refresh-token\"}"
                : isRootRequest
                    ? "{\"mimeType\":\"application/vnd.google-apps.folder\",\"trashed\":false,\"capabilities\":{\"canAddChildren\":true}}"
                    : "{\"user\":{\"emailAddress\":\"owner@example.com\"}}";
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            });
        }
    }
}
