using System.Net;
using Google;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;
using NihomeBackend.Services.GoogleDrive;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class ProjectDriveAccessSyncTests : IDisposable
{
    private const int Pm = 1;
    private const int Member = 2;
    private const int ProjectId = 10;
    private const string Crm = "crm-folder";
    private const string Survey = "survey-folder";
    private const string Finance = "finance-folder";

    private readonly AppDbContext db = DbContextFactory.Create();
    private readonly Mock<IGoogleDriveAdapter> drive = new();
    private readonly Mock<INotificationService> notifications = new();
    private readonly Dictionary<string, List<DrivePermission>> permissions = [];
    private readonly Dictionary<string, List<string>> subfolders = new() { [Crm] = [Survey] };
    private readonly Dictionary<int, HashSet<string>> codes = new()
    {
        [Pm] = ["operations.projects.view"],
        [Member] = ["operations.projects.view", "crm.opportunities.view", "crm.surveys.view"],
    };
    private readonly GoogleDriveOptions options = new() { Enabled = true, SyncFolderAccess = true, RefreshToken = "token" };
    private readonly ProjectDocumentService documents;
    private readonly ProjectDriveAccessSync sync;
    private Exception? grantFailure;
    private Exception? revokeFailure;
    private bool writableRoot = true;
    private string grantType = "user";
    private string? unlistedFolder;
    private Exception listFailure = new HttpRequestException("timeout");
    private bool revokeIgnored;
    private int grants;
    private readonly Mock<IAuditLogger> audit = new();

    public ProjectDriveAccessSyncTests()
    {
        db.Users.AddRange(
            new ApplicationUser { Id = Pm, PhoneNumber = "0900000001", FullName = "PM", Email = "pm@nicon.vn", PasswordHash = "x" },
            new ApplicationUser { Id = Member, PhoneNumber = "0900000002", FullName = "Member", Email = "Member@nicon.vn", PasswordHash = "x" });
        db.OperationalProjects.Add(new OperationalProject { Id = ProjectId, Code = "PJ-001", Name = "Tower", ProjectManagerUserId = Pm });
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = ProjectId,
            UserId = Member,
            StartedAt = DateTime.UtcNow.AddDays(-1),
        });
        AddFolder(ProjectDocumentCategory.CrmPreDesign, Crm);
        AddFolder(ProjectDocumentCategory.Survey, Survey);
        AddFolder(ProjectDocumentCategory.Finance, Finance);
        db.SaveChanges();

        drive.Setup(d => d.CheckConnectionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new DriveConnection("drive@nicon.vn", "Root", "link", true, false, true, writableRoot));
        drive.Setup(d => d.ListSubfoldersAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<string> parents, CancellationToken _) =>
                unlistedFolder is not null && parents.Contains(unlistedFolder)
                    ? throw listFailure
                    : parents.SelectMany(parent => (subfolders.GetValueOrDefault(parent) ?? [])
                        .Select(child => new DriveSubfolder(parent, child))).ToList());
        drive.Setup(d => d.ListPermissionsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string folder, CancellationToken _) => Permissions(folder).ToList());
        drive.Setup(d => d.GrantReaderAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string folder, string email, CancellationToken _) =>
            {
                if (grantFailure is not null) return Task.FromException<DrivePermission>(grantFailure);
                var created = new DrivePermission($"p{++grants}", grantType, email, "reader");
                Permissions(folder).Add(created);
                return Task.FromResult(created);
            });
        drive.Setup(d => d.RevokePermissionAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string folder, string id, CancellationToken _) =>
            {
                if (revokeFailure is not null) return Task.FromException(revokeFailure);
                if (!revokeIgnored) Permissions(folder).RemoveAll(item => item.Id == id);
                return Task.CompletedTask;
            });

        var permissionService = new Mock<IPermissionService>();
        permissionService.Setup(p => p.GetForUserAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int userId, CancellationToken _) => codes[userId]);
        var access = new Mock<IProjectAccessService>();
        access.Setup(a => a.GetAccessibleDesignProjectIdsAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int>());
        var settings = new TestGoogleDriveSettingsStore(options);
        documents = new ProjectDocumentService(db, Mock.Of<IProjectDocumentStorageService>(), drive.Object,
            Mock.Of<IProjectDriveFolderService>(), settings, permissionService.Object, access.Object);
        sync = new ProjectDriveAccessSync(db, drive.Object, settings, documents,
            new CompanyEmailRule(db, permissionService.Object, audit.Object), audit.Object, notifications.Object,
            NullLogger<ProjectDriveAccessSync>.Instance);
    }

    public void Dispose() => db.Dispose();

    [Fact]
    public async Task Team_gets_only_the_folders_they_can_read_and_a_parent_grant_covers_its_child()
    {
        await RunRound();

        Assert.Equal(["member@nicon.vn", "pm@nicon.vn"], Emails(Crm));
        // The PM opens every category, the member has no finance permission.
        Assert.Equal(["pm@nicon.vn"], Emails(Finance));
        Assert.Empty(Emails(Survey));
        Assert.All(await Rows(), row => Assert.Equal(DriveAccessStatus.Granted, row.Status));
    }

    [Fact]
    public async Task A_folder_with_a_file_the_person_cannot_read_is_not_shared_even_after_a_web_delete()
    {
        db.ProjectDocuments.Add(Document(ProjectDocumentCategory.CrmPreDesign, ProjectDocumentSourceModule.Legal,
            ProjectDocumentSyncStatus.Deleted));
        await db.SaveChangesAsync();

        await RunRound();

        Assert.Equal(["pm@nicon.vn"], Emails(Crm));
        // The nested folder holds nothing closed to them.
        Assert.Equal(["member@nicon.vn"], Emails(Survey));
    }

    [Fact]
    public async Task Leaving_the_team_revokes_and_switching_off_revokes_everyone()
    {
        await RunRound();
        (await db.OperationalProjectMembers.SingleAsync()).EndedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        await RunRound();
        Assert.Equal(["pm@nicon.vn"], Emails(Crm));

        options.SyncFolderAccess = false;
        await RunRound();
        Assert.Empty(Emails(Crm));
        Assert.Empty(Emails(Finance));
        Assert.Empty(await Rows());
    }

    [Fact]
    public async Task A_permission_given_by_hand_is_never_removed()
    {
        Permissions(Crm).Add(new DrivePermission("manual", "user", "member@nicon.vn", "reader"));
        await RunRound();
        Assert.Equal(DriveAccessStatus.External, (await Row(Member, Crm)).Status);

        (await db.OperationalProjectMembers.SingleAsync()).EndedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await RunRound();

        Assert.Contains("member@nicon.vn", Emails(Crm));
        var row = await Row(Member, Crm);
        Assert.Equal((DriveAccessStatus.StillEffective, DriveAccessReasons.StillShared), (row.Status, row.Error));
        notifications.Verify(n => n.CreateForAdminsAsync("GoogleDrive", It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task A_role_raised_by_hand_is_kept_and_reported()
    {
        await RunRound();
        var list = Permissions(Crm);
        var granted = list.Single(item => item.Email == "member@nicon.vn");
        list[list.IndexOf(granted)] = granted with { Role = "writer" };
        (await db.OperationalProjectMembers.SingleAsync()).EndedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        await RunRound();

        Assert.Contains("member@nicon.vn", Emails(Crm));
        var row = await Row(Member, Crm);
        Assert.Equal(DriveAccessStatus.StillEffective, row.Status);
        row.NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
        await RunRound();
        audit.Verify(log => log.Log(It.Is<AuditEvent>(item => item.Action == "drive.folder-access.still-shared")),
            Times.Once());
    }

    [Fact]
    public async Task An_outside_email_and_an_unknown_subfolder_are_listed_instead_of_granted()
    {
        (await db.Users.SingleAsync(user => user.Id == Member)).Email = "member@gmail.com";
        await db.SaveChangesAsync();
        subfolders[Finance] = ["hand-made"];

        await RunRound();

        var problems = await sync.ListProblemsAsync();
        Assert.Contains(problems, item => item.UserName == "Member" && item.Reason == DriveAccessReasons.EmailDomain);
        Assert.Contains(problems, item => item.UserName == "PM" && item.Reason == DriveAccessReasons.UnknownSubfolder &&
            item.FolderPath == "07_TaiChinh");
        Assert.Empty(Emails(Finance));
        Assert.Equal(["pm@nicon.vn"], Emails(Crm));
        audit.Verify(log => log.Log(It.Is<AuditEvent>(item => item.Status == AuditStatus.Failure &&
            item.Message!.Contains(DriveAccessReasons.UnknownSubfolder))), Times.Once);

        subfolders[Finance] = [];
        await RunRound();
        Assert.Equal(["pm@nicon.vn"], Emails(Finance));
    }

    [Fact]
    public async Task A_refused_grant_stops_after_three_tries_until_retry()
    {
        options.Folders.Finance = "07_TaiChinh";
        grantFailure = new GoogleApiException("drive", "forbidden") { HttpStatusCode = HttpStatusCode.Forbidden };
        await RunRound();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            foreach (var due in await db.ProjectDriveAccessGrants.Where(item => item.NextAttemptAt != null).ToListAsync())
                due.NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
            await db.SaveChangesAsync();
            await RunRound();
        }

        var row = await Row(Pm, Finance);
        Assert.Equal((DriveAccessStatus.Failed, DriveAccessReasons.PermissionDenied, 3, (DateTime?)null),
            (row.Status, row.Error, row.Attempts, row.NextAttemptAt));

        // Shared by hand meanwhile: it is not adopted as a system grant.
        grantFailure = null;
        Permissions(Finance).Add(new DrivePermission("manual", "user", "pm@nicon.vn", "reader"));
        Assert.True(await sync.RetryAsync(row.Id));
        await RunRound();
        Assert.Equal(DriveAccessStatus.External, (await Row(Pm, Finance)).Status);
    }

    [Fact]
    public async Task A_create_with_no_answer_is_adopted_on_the_next_pass()
    {
        grantFailure = new HttpRequestException("timeout");
        await RunRound();
        var row = await Row(Pm, Finance);
        Assert.Equal((DriveAccessStatus.Granting, DriveAccessReasons.Transient, 0), (row.Status, row.Error, row.Attempts));

        grantFailure = null;
        Permissions(Finance).Add(new DrivePermission("lost", "user", "pm@nicon.vn", "reader"));
        row.NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
        await RunRound();

        Assert.Equal((DriveAccessStatus.Granted, "lost"), ((await Row(Pm, Finance)).Status, (await Row(Pm, Finance)).PermissionId));
    }

    [Fact]
    public async Task Nothing_changes_while_the_connected_account_cannot_write_the_root()
    {
        await RunRound();
        options.SyncFolderAccess = false;
        writableRoot = false;

        await RunRound();

        Assert.NotEmpty(await Rows());
        Assert.NotEmpty(Emails(Crm));
    }

    [Fact]
    public async Task A_file_the_member_cannot_read_reaches_the_folder_only_after_their_access_is_gone()
    {
        await RunRound();
        var file = Document(ProjectDocumentCategory.CrmPreDesign, ProjectDocumentSourceModule.Legal,
            ProjectDocumentSyncStatus.Pending);
        db.ProjectDocuments.Add(file);
        await db.SaveChangesAsync();
        var folder = await db.ProjectDriveFolders.SingleAsync(item => item.DriveFolderId == Crm);
        revokeFailure = new HttpRequestException("timeout");

        Assert.False(await sync.ClearForUploadAsync(file, folder));

        revokeFailure = null;
        var row = await Row(Member, Crm);
        row.NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
        Assert.True(await sync.ClearForUploadAsync(file, folder));
        Assert.Equal(["pm@nicon.vn"], Emails(Crm));
    }

    [Fact]
    public async Task A_row_changed_by_someone_else_keeps_the_file_waiting()
    {
        await RunRound();
        var file = Document(ProjectDocumentCategory.CrmPreDesign, ProjectDocumentSourceModule.Legal,
            ProjectDocumentSyncStatus.Pending);
        db.ProjectDocuments.Add(file);
        await db.SaveChangesAsync();
        var folder = await db.ProjectDriveFolders.SingleAsync(item => item.DriveFolderId == Crm);
        // Retry is pressed while the folder is being cleared: the save hits a concurrency conflict.
        db.Entry(await Row(Member, Crm)).Property(item => item.RowVersion).OriginalValue = [1];

        Assert.False(await sync.ClearForUploadAsync(file, folder));
        Assert.Contains("member@nicon.vn", Emails(Crm));
        Assert.True(await sync.ClearForUploadAsync(file, folder));
    }

    [Fact]
    public async Task A_group_address_is_taken_back_even_when_the_first_revoke_fails()
    {
        grantType = "group";
        revokeFailure = new GoogleApiException("drive", "forbidden") { HttpStatusCode = HttpStatusCode.Forbidden };
        await RunRound();
        var row = await Row(Pm, Finance);
        Assert.Equal(DriveAccessStatus.Granting, row.Status);

        revokeFailure = null;
        row.NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
        await RunRound();

        row = await Row(Pm, Finance);
        Assert.Equal((DriveAccessStatus.Failed, DriveAccessReasons.EmailIsGroup), (row.Status, row.Error));
        Assert.Empty(Emails(Finance));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_group_share_waiting_to_go_is_never_created_again(bool alreadyGone, bool raisedByHand)
    {
        grantType = "group";
        revokeFailure = new HttpRequestException("timeout");
        await RunRound();
        revokeFailure = null;
        // The first revoke may have worked with its answer lost, or someone may have raised the role.
        if (alreadyGone) Permissions(Finance).Clear();
        if (raisedByHand) Permissions(Finance)[0] = Permissions(Finance)[0] with { Role = "writer" };
        var row = await Row(Pm, Finance);
        row.NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
        unlistedFolder = Finance;
        drive.Invocations.Clear();

        await RunRound();

        drive.Verify(d => d.GrantReaderAsync(Finance, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        row = await Row(Pm, Finance);
        Assert.Equal(
            raisedByHand
                ? (DriveAccessStatus.StillEffective, DriveAccessReasons.StillShared)
                : (DriveAccessStatus.Failed, DriveAccessReasons.EmailIsGroup),
            (row.Status, row.Error));
        Assert.Equal(raisedByHand ? 1 : 0, Permissions(Finance).Count);
    }

    // FR-028: with no answer to the create, the share may be a group's, so the file does not trust it.
    [Fact]
    public async Task An_upload_first_settles_a_grant_that_got_no_answer()
    {
        await RunRound();
        var file = Document(ProjectDocumentCategory.CrmPreDesign, ProjectDocumentSourceModule.Crm,
            ProjectDocumentSyncStatus.Pending);
        db.ProjectDocuments.Add(file);
        var row = await Row(Pm, Crm);
        row.Status = DriveAccessStatus.Granting;
        row.PermissionId = null;
        await db.SaveChangesAsync();
        var folder = await db.ProjectDriveFolders.SingleAsync(item => item.DriveFolderId == Crm);

        Assert.True(await sync.ClearForUploadAsync(file, folder));

        Assert.DoesNotContain("pm@nicon.vn", Emails(Crm));
    }

    [Fact]
    public async Task Spaces_around_a_folder_name_do_not_hide_the_folder_above()
    {
        options.Folders.SurveyMedia = "01_CoHoi_BaoGia / 01_KhaoSat";

        await RunRound();

        Assert.DoesNotContain(await Rows(), row => row.DriveFolderId == Survey);
        Assert.Contains("pm@nicon.vn", Emails(Crm));
    }

    [Fact]
    public async Task Folders_Drive_will_not_list_still_lose_leavers_and_show_who_waits()
    {
        await RunRound();
        (await db.OperationalProjectMembers.SingleAsync()).EndedAt = DateTime.UtcNow;
        db.ProjectDriveAccessGrants.Remove(await Row(Pm, Finance));
        await db.SaveChangesAsync();
        Permissions(Finance).Clear();
        unlistedFolder = Crm;

        await RunRound();

        Assert.DoesNotContain("member@nicon.vn", Emails(Crm));
        Assert.Empty(Emails(Finance));
        var problem = Assert.Single(await sync.ListProblemsAsync());
        Assert.Equal(("PM", DriveAccessReasons.Transient), (problem.UserName, problem.Reason));

        unlistedFolder = null;
        (await Row(Pm, Finance)).NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
        await RunRound();
        Assert.Equal(["pm@nicon.vn"], Emails(Finance));
        Assert.Empty(await sync.ListProblemsAsync());
    }

    [Fact]
    public async Task A_create_that_may_have_worked_is_still_taken_back_after_a_refused_retry()
    {
        grantFailure = new HttpRequestException("timeout");
        await RunRound();
        Permissions(Finance).Add(new DrivePermission("lost", "user", "pm@nicon.vn", "reader"));
        var row = await Row(Pm, Finance);
        row.NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
        drive.SetupSequence(d => d.ListPermissionsAsync(Finance, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new GoogleApiException("drive", "forbidden") { HttpStatusCode = HttpStatusCode.Forbidden })
            .ReturnsAsync(() => Permissions(Finance).ToList())
            .ReturnsAsync(() => Permissions(Finance).ToList())
            .ReturnsAsync(() => Permissions(Finance).ToList());

        await RunRound();
        Assert.Equal(DriveAccessStatus.Granting, (await Row(Pm, Finance)).Status);
        options.SyncFolderAccess = false;
        await RunRound();

        Assert.Empty(Emails(Finance));
    }

    [Fact]
    public async Task A_share_under_another_address_of_the_account_is_not_taken_as_ours()
    {
        Permissions(Finance).Add(new DrivePermission("same-account", "user", "pm.alias@nicon.vn", "reader"));
        drive.Setup(d => d.GrantReaderAsync(Finance, "pm@nicon.vn", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DrivePermission("same-account", "user", "pm.alias@nicon.vn", "reader"));

        await RunRound();

        Assert.Equal(DriveAccessStatus.External, (await Row(Pm, Finance)).Status);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, true, false, true)]
    [InlineData(false, true, true, true, HardDeleteItem.DriveNotFoundCode)]
    public async Task A_missing_folder_is_reported_and_closes_only_when_no_Project_holds_it(
        bool stillBound, bool projectDeleted, bool reported, bool deletedOnDrive = false, string? deleteCode = null)
    {
        await RunRound();
        if (projectDeleted)
        {
            db.OperationalProjectMembers.RemoveRange(await db.OperationalProjectMembers.ToListAsync());
            db.OperationalProjects.Remove(await db.OperationalProjects.SingleAsync());
        }

        if (deletedOnDrive)
            db.HardDeleteItems.Add(new HardDeleteItem
            {
                OperationId = Guid.NewGuid(),
                Kind = HardDeleteItemKind.DriveFolder,
                Status = HardDeleteItemStatus.Completed,
                ActionIdentifier = Finance,
                LastErrorCode = deleteCode,
            });
        if (!stillBound)
            db.ProjectDriveFolders.Remove(await db.ProjectDriveFolders.SingleAsync(item => item.DriveFolderId == Finance));
        await db.SaveChangesAsync();
        drive.Setup(d => d.ListPermissionsAsync(Finance, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new GoogleApiException("drive", "missing") { HttpStatusCode = HttpStatusCode.NotFound });
        options.SyncFolderAccess = false;

        await RunRound();

        var left = await Rows();
        if (stillBound)
            Assert.Equal((Finance, DriveAccessReasons.FolderMissing),
                Assert.Single(left.Select(row => (row.DriveFolderId, row.Error)).Distinct()));
        else Assert.Empty(left);
        notifications.Verify(n => n.CreateForAdminsAsync("GoogleDrive", It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>()), reported ? Times.Once() : Times.Never());
    }

    [Fact]
    public async Task Inherited_access_is_neither_adopted_nor_removed()
    {
        Permissions(Finance).Add(new DrivePermission("member-of-drive", "user", "pm@nicon.vn", "reader", true));
        await RunRound();
        Assert.Equal(DriveAccessStatus.External, (await Row(Pm, Finance)).Status);

        options.SyncFolderAccess = false;
        await RunRound();

        Assert.Equal(["pm@nicon.vn"], Emails(Finance));
        drive.Verify(d => d.RevokePermissionAsync(Finance, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Retry_on_a_blocked_row_does_not_keep_the_pass_due()
    {
        (await db.Users.SingleAsync(user => user.Id == Member)).Email = "member@gmail.com";
        await db.SaveChangesAsync();
        await RunRound();
        Assert.True(await sync.RetryAsync((await Row(Member, Crm)).Id));

        await RunRound();

        Assert.False(await HasDueRow());
    }

    [Theory]
    [InlineData("locked")]
    [InlineData("permissionRemoved")]
    [InlineData("designMemberOnly")]
    public async Task Losing_eligibility_revokes(string change)
    {
        await RunRound();
        if (change == "locked") (await db.Users.SingleAsync(user => user.Id == Member)).IsActive = false;
        if (change == "permissionRemoved") codes[Member].Clear();
        if (change == "designMemberOnly") (await db.OperationalProjectMembers.SingleAsync()).DesignProjectId = 99;
        await db.SaveChangesAsync();

        await RunRound();

        Assert.Equal(["pm@nicon.vn"], Emails(Crm));
        Assert.Empty(Emails(Survey));
    }

    [Theory]
    [InlineData(false, true, DriveAccessReasons.RevokePending)]
    [InlineData(true, false, DriveAccessReasons.DriveOff)]
    public async Task Access_still_out_is_listed_while_it_cannot_be_trusted_to_go(
        bool switchOn, bool driveOn, string reason)
    {
        await RunRound();
        options.SyncFolderAccess = switchOn;
        options.Enabled = driveOn;

        var listed = await sync.ListProblemsAsync();

        Assert.NotEmpty(listed);
        Assert.All(listed, item => Assert.Equal((reason, false), (item.Reason, item.CanRetry)));
    }

    [Fact]
    public async Task With_drive_off_a_refused_grant_is_not_listed()
    {
        await RunRound();
        var refused = await db.ProjectDriveAccessGrants.FirstAsync();
        refused.Status = DriveAccessStatus.Failed;
        refused.Error = DriveAccessReasons.PermissionDenied;
        await db.SaveChangesAsync();
        options.Enabled = false;

        Assert.DoesNotContain(await sync.ListProblemsAsync(), item => item.Id == refused.Id);
    }

    [Fact]
    public async Task With_a_root_that_cannot_be_written_all_access_still_out_is_listed()
    {
        await RunRound();
        drive.Setup(d => d.CheckConnectionAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("token revoked"));

        var listed = await sync.ListProblemsAsync();

        Assert.NotEmpty(listed);
        Assert.All(listed, item => Assert.Equal(DriveAccessReasons.DriveOff, item.Reason));
    }

    // FR-026: the web opens Project documents only with the project view permission.
    [Fact]
    public async Task A_manager_who_cannot_open_the_project_on_the_web_loses_the_folders()
    {
        await RunRound();
        codes[Pm] = [];

        await RunRound();

        Assert.DoesNotContain("pm@nicon.vn", Emails(Crm));
        Assert.Empty(Emails(Finance));
    }

    // FR-028: a file must not reach a folder that an old or closed address still opens.
    [Theory]
    [InlineData("member.new@nicon.vn", true)]
    [InlineData("member@nicon.vn", false)]
    [InlineData("member@gmail.com", true)]
    public async Task An_upload_first_removes_an_address_that_is_no_longer_the_persons(string email, bool active)
    {
        await RunRound();
        var file = Document(ProjectDocumentCategory.CrmPreDesign, ProjectDocumentSourceModule.Crm,
            ProjectDocumentSyncStatus.Pending);
        db.ProjectDocuments.Add(file);
        var user = await db.Users.SingleAsync(item => item.Id == Member);
        user.Email = email;
        user.IsActive = active;
        await db.SaveChangesAsync();
        var folder = await db.ProjectDriveFolders.SingleAsync(item => item.DriveFolderId == Crm);

        Assert.True(await sync.ClearForUploadAsync(file, folder));

        Assert.Equal(["pm@nicon.vn"], Emails(Crm));
    }

    // FR-028: after a path change the old folder may sit above the new one.
    [Fact]
    public async Task An_upload_first_removes_a_share_on_a_folder_no_category_points_at_any_more()
    {
        await RunRound();
        var file = Document(ProjectDocumentCategory.CrmPreDesign, ProjectDocumentSourceModule.Legal,
            ProjectDocumentSyncStatus.Pending);
        db.ProjectDocuments.Add(file);
        var folder = await db.ProjectDriveFolders.SingleAsync(item => item.DriveFolderId == Crm);
        folder.DriveFolderId = "moved-crm-folder";
        await db.SaveChangesAsync();

        Assert.True(await sync.ClearForUploadAsync(file, folder));

        Assert.Equal(["pm@nicon.vn"], Emails(Crm));
    }

    // FR-032: retries count against the budget like new grants.
    [Theory]
    [InlineData(DriveAccessStatus.Failed)]
    [InlineData(DriveAccessStatus.Granting)]
    [InlineData(DriveAccessStatus.Failed, DriveAccessReasons.EmailDomain)]
    public async Task Retried_grants_of_one_project_are_spread_over_passes(
        DriveAccessStatus status, string error = DriveAccessReasons.Transient)
    {
        await RunRound();
        foreach (var row in await Rows())
        {
            row.Status = status;
            row.Error = status == DriveAccessStatus.Failed ? error : null;
            // An interrupted grant and a cleared block carry no retry time.
            row.NextAttemptAt = status == DriveAccessStatus.Failed && error == DriveAccessReasons.Transient
                ? DateTime.UtcNow.AddMinutes(-1)
                : null;
            row.PermissionId = null;
            Permissions(row.DriveFolderId).Clear();
        }
        await db.SaveChangesAsync();
        var due = (await Rows()).Count;
        var before = grants;

        await sync.RunAsync(new DriveAccessPosition(null, 0), TimeSpan.Zero);

        // One from the due walk and one from the folder walk.
        Assert.InRange(grants - before, 1, 2);
        Assert.True(due > 2);
    }

    // FR-028: a group holds people who may not read the file, whoever the row is for.
    [Fact]
    public async Task An_upload_waits_for_a_group_share_to_be_taken_back()
    {
        await RunRound();
        var file = Document(ProjectDocumentCategory.CrmPreDesign, ProjectDocumentSourceModule.Crm,
            ProjectDocumentSyncStatus.Pending);
        db.ProjectDocuments.Add(file);
        var row = await Row(Pm, Crm);
        var share = Permissions(Crm).Single(item => item.Email == "pm@nicon.vn");
        Permissions(Crm)[Permissions(Crm).IndexOf(share)] = share with { Type = "group" };
        row.Status = DriveAccessStatus.Granting;
        await db.SaveChangesAsync();
        var folder = await db.ProjectDriveFolders.SingleAsync(item => item.DriveFolderId == Crm);
        revokeFailure = new HttpRequestException("timeout");

        Assert.False(await sync.ClearForUploadAsync(file, folder));
        // The failed removal waits for its retry, and so does the file.
        revokeFailure = null;
        Assert.False(await sync.ClearForUploadAsync(file, folder));

        row = await Row(Pm, Crm);
        row.NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
        Assert.True(await sync.ClearForUploadAsync(file, folder));
        Assert.DoesNotContain("pm@nicon.vn", Emails(Crm));
    }

    // Drive may show the share under the group's primary address; its id is what was recorded.
    [Fact]
    public async Task An_upload_takes_back_a_group_share_listed_under_another_address()
    {
        await RunRound();
        var file = Document(ProjectDocumentCategory.CrmPreDesign, ProjectDocumentSourceModule.Crm,
            ProjectDocumentSyncStatus.Pending);
        db.ProjectDocuments.Add(file);
        var row = await Row(Pm, Crm);
        var index = Permissions(Crm).FindIndex(item => item.Id == row.PermissionId);
        Permissions(Crm)[index] = Permissions(Crm)[index] with { Type = "group", Email = "team@nicon.vn" };
        row.Status = DriveAccessStatus.Granting;
        await db.SaveChangesAsync();
        var folder = await db.ProjectDriveFolders.SingleAsync(item => item.DriveFolderId == Crm);

        Assert.True(await sync.ClearForUploadAsync(file, folder));

        Assert.DoesNotContain("team@nicon.vn", Emails(Crm));
    }

    [Fact]
    public async Task A_refused_group_address_cannot_be_retried()
    {
        grantType = "group";
        await RunRound();
        var row = await Row(Pm, Finance);
        var problem = (await sync.ListProblemsAsync()).Single(item => item.Id == row.Id);
        Assert.False(problem.CanRetry);

        Assert.False(await sync.RetryAsync(row.Id));
        drive.Invocations.Clear();
        await RunRound();

        drive.Verify(d => d.GrantReaderAsync(Finance, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // The create got no answer and Drive then answers with a share someone had made by hand.
    [Fact]
    public async Task A_share_made_by_hand_before_an_unanswered_create_is_not_taken_as_ours()
    {
        var manual = new DrivePermission("manual", "user", "pm.alias@nicon.vn", "reader");
        Permissions(Finance).Add(manual);
        grantFailure = new HttpRequestException("timeout");
        await RunRound();
        grantFailure = null;
        drive.Setup(d => d.GrantReaderAsync(Finance, "pm@nicon.vn", It.IsAny<CancellationToken>()))
            .ReturnsAsync(manual);
        var row = await Row(Pm, Finance);
        row.NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();

        await RunRound();
        Assert.Equal(DriveAccessStatus.External, (await Row(Pm, Finance)).Status);
        options.SyncFolderAccess = false;
        await RunRound();

        Assert.Contains("pm.alias@nicon.vn", Emails(Finance));
    }

    [Fact]
    public async Task Retried_grants_of_many_projects_do_not_all_run_in_one_pass()
    {
        await AddSecondProject();
        await RunRound();
        foreach (var row in await Rows())
        {
            row.Status = DriveAccessStatus.Failed;
            row.Error = DriveAccessReasons.Transient;
            row.NextAttemptAt = DateTime.UtcNow.AddMinutes(row.OperationalProjectId == ProjectId ? -2 : -1);
            row.PermissionId = null;
            Permissions(row.DriveFolderId).Clear();
        }
        await db.SaveChangesAsync();
        drive.Invocations.Clear();

        await sync.RunAsync(new DriveAccessPosition(null, null), TimeSpan.Zero);

        drive.Verify(d => d.ListSubfoldersAsync(
            It.Is<IReadOnlyCollection<string>>(folders => folders.Contains(SecondCrm)),
            It.IsAny<CancellationToken>()), Times.Never);
        Assert.NotEmpty(Emails(Crm));
    }

    [Fact]
    public async Task A_folder_listing_that_timed_out_is_tried_again_after_a_minute()
    {
        unlistedFolder = Crm;

        await RunRound();

        var waiting = await Rows();
        Assert.NotEmpty(waiting);
        Assert.All(waiting, row => Assert.InRange(row.NextAttemptAt ?? default,
            DateTime.UtcNow, DateTime.UtcNow.AddMinutes(1)));
    }

    // The account's other address: the create that got no answer may have made this one.
    [Theory]
    [InlineData("user")]
    [InlineData("group")]
    public async Task A_leaver_with_an_unanswered_create_is_not_closed_while_an_unknown_share_is_there(string type)
    {
        grantFailure = new HttpRequestException("timeout");
        await RunRound();
        Permissions(Crm).Add(new DrivePermission("lost", type, "member.primary@nicon.vn", "reader"));
        await EndMembership(ProjectId);

        await RunRound();

        var row = await Row(Member, Crm);
        Assert.Equal((DriveAccessStatus.Granting, DriveAccessReasons.StillShared), (row.Status, row.Error));
        Permissions(Crm).Clear();
        await RunRound();
        Assert.DoesNotContain(await Rows(), item => item.UserId == Member);
    }

    [Fact]
    public async Task A_share_that_was_there_before_the_create_is_never_adopted_by_its_address()
    {
        var manual = new DrivePermission("manual", "user", "pm.alias@nicon.vn", "reader");
        Permissions(Finance).Add(manual);
        grantFailure = new HttpRequestException("timeout");
        await RunRound();
        grantFailure = null;
        Permissions(Finance)[0] = manual with { Email = "pm@nicon.vn" };
        (await Row(Pm, Finance)).NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();

        await RunRound();
        options.SyncFolderAccess = false;
        await RunRound();

        Assert.Contains("pm@nicon.vn", Emails(Finance));
    }

    // Drive answers "not found" for a removal it did not make too.
    [Fact]
    public async Task A_group_share_still_listed_after_its_removal_stays_on_record()
    {
        grantType = "group";
        revokeIgnored = true;

        await RunRound();

        var row = await Row(Pm, Finance);
        Assert.Equal((DriveAccessStatus.Granting, DriveAccessReasons.StillShared), (row.Status, row.Error));
        Assert.NotNull(row.PermissionId);
    }

    // Drive may list the share under another address than the one recorded.
    [Fact]
    public async Task A_removal_Drive_did_not_make_keeps_the_row_until_the_share_is_gone()
    {
        await RunRound();
        var share = Permissions(Crm).Single(item => item.Email == "Member@nicon.vn".ToLowerInvariant());
        Permissions(Crm)[Permissions(Crm).IndexOf(share)] = share with { Email = "member.primary@nicon.vn" };
        revokeIgnored = true;
        await EndMembership(ProjectId);

        await RunRound();

        var row = await Row(Member, Crm);
        Assert.Equal((DriveAccessStatus.Revoking, DriveAccessReasons.StillShared), (row.Status, row.Error));
        revokeIgnored = false;
        row.NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
        await RunRound();
        Assert.DoesNotContain(await Rows(), item => item.UserId == Member);
    }

    [Fact]
    public async Task A_refused_group_address_stays_refused_through_another_block()
    {
        grantType = "group";
        await RunRound();
        subfolders[Finance] = ["stranger"];
        await RunRound();
        subfolders.Remove(Finance);
        drive.Invocations.Clear();

        await RunRound();

        drive.Verify(d => d.GrantReaderAsync(Finance, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_folder_listing_Drive_refuses_is_reported_as_refused()
    {
        unlistedFolder = Crm;
        listFailure = new GoogleApiException("drive", "forbidden") { HttpStatusCode = HttpStatusCode.Forbidden };

        await RunRound();

        Assert.All(await Rows(), row =>
        {
            Assert.Equal(DriveAccessReasons.PermissionDenied, row.Error);
            Assert.NotNull(row.NextAttemptAt);
        });
    }

    [Fact]
    public async Task A_waiting_row_shows_the_latest_reason_the_folder_cannot_be_listed()
    {
        unlistedFolder = Crm;
        await RunRound();
        listFailure = new GoogleApiException("drive", "forbidden") { HttpStatusCode = HttpStatusCode.Forbidden };
        foreach (var row in await Rows()) row.NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();

        await RunRound();

        Assert.All(await Rows(), row => Assert.Equal(DriveAccessReasons.PermissionDenied, row.Error));
    }

    // A refused group leaves a row with no share, which explains nothing that is on the folder.
    [Fact]
    public async Task A_refused_row_does_not_account_for_an_unknown_share_with_its_address()
    {
        grantFailure = new HttpRequestException("timeout");
        await RunRound();
        Permissions(Crm).Add(new DrivePermission("lost", "group", "team@nicon.vn", "reader"));
        db.ProjectDriveAccessGrants.Add(new ProjectDriveAccessGrant
        {
            OperationalProjectId = ProjectId,
            UserId = 99,
            Category = ProjectDocumentCategory.CrmPreDesign,
            DriveFolderId = Crm,
            Email = "team@nicon.vn",
            Status = DriveAccessStatus.Failed,
            Error = DriveAccessReasons.EmailIsGroup,
        });
        await db.SaveChangesAsync();
        await EndMembership(ProjectId);

        await RunRound();

        Assert.Equal(DriveAccessStatus.Granting, (await Row(Member, Crm)).Status);
    }

    [Fact]
    public async Task A_raised_share_under_another_address_stays_on_the_list_at_the_next_check()
    {
        await RunRound();
        var share = Permissions(Crm).Single(item => item.Email == "member@nicon.vn");
        Permissions(Crm)[Permissions(Crm).IndexOf(share)] =
            share with { Email = "member.primary@nicon.vn", Role = "writer" };
        await EndMembership(ProjectId);
        await RunRound();
        (await Row(Member, Crm)).NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();

        await RunRound();

        Assert.Equal(DriveAccessStatus.StillEffective, (await Row(Member, Crm)).Status);
    }

    [Fact]
    public async Task A_row_with_no_retry_date_shows_why_the_folder_can_no_longer_be_listed()
    {
        subfolders[Crm] = ["stranger"];
        await RunRound();
        unlistedFolder = Crm;

        await RunRound();

        var row = await Row(Member, Crm);
        Assert.Equal(DriveAccessReasons.Transient, row.Error);
        Assert.NotNull(row.NextAttemptAt);
    }

    // FR-028: taking back a group's share is a revocation, so it goes before any grant.
    [Fact]
    public async Task A_group_share_still_to_be_taken_back_goes_before_any_grant()
    {
        await AddSecondProject();
        await RunRound();
        var group = await Row(Pm, Finance);
        Permissions(Finance)[0] = Permissions(Finance)[0] with { Type = "group" };
        group.Status = DriveAccessStatus.Granting;
        group.NextAttemptAt = DateTime.UtcNow.AddMinutes(-1);
        var retried = await Row(Pm, SecondCrm);
        retried.Status = DriveAccessStatus.Failed;
        retried.Error = DriveAccessReasons.Transient;
        retried.NextAttemptAt = DateTime.UtcNow.AddMinutes(-2);
        Permissions(SecondCrm).RemoveAll(item => item.Email == "pm@nicon.vn");
        await db.SaveChangesAsync();
        drive.Invocations.Clear();

        await RunRound();

        var calls = drive.Invocations.Select(call => call.Method.Name).ToList();
        var revoked = calls.IndexOf(nameof(IGoogleDriveAdapter.RevokePermissionAsync));
        var granted = calls.IndexOf(nameof(IGoogleDriveAdapter.GrantReaderAsync));
        Assert.True(revoked >= 0 && granted >= 0 && revoked < granted, string.Join(", ", calls));
    }

    private Task<DriveAccessPosition> RunRound() =>
        sync.RunAsync(new DriveAccessPosition(0, 0), TimeSpan.FromMinutes(1));

    private async Task<bool> HasDueRow() => await sync.NextDueAsync() <= DateTime.UtcNow;

    private const int SecondProject = 11;
    private const string SecondCrm = "second-crm-folder";

    // A second Project the same member works on, in the same state as the first after a round.
    private async Task AddSecondProject()
    {
        db.OperationalProjects.Add(new OperationalProject
        {
            Id = SecondProject,
            Code = "PJ-002",
            Name = "Depot",
            ProjectManagerUserId = Pm,
        });
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = SecondProject,
            UserId = Member,
            StartedAt = DateTime.UtcNow.AddDays(-1),
        });
        db.ProjectDriveFolders.Add(new ProjectDriveFolder
        {
            OperationalProjectId = SecondProject,
            Category = ProjectDocumentCategory.CrmPreDesign,
            DriveFolderId = SecondCrm,
        });
        await db.SaveChangesAsync();
    }

    private async Task EndMembership(int projectId)
    {
        await db.OperationalProjectMembers.Where(item => item.OperationalProjectId == projectId)
            .ForEachAsync(item => item.EndedAt = DateTime.UtcNow);
        await db.SaveChangesAsync();
    }

    // FR-032: a pass that runs out of time remembers where it was, and all revocations come before any grant.
    [Fact]
    public async Task Passes_resume_by_project_and_revoke_everywhere_before_granting()
    {
        await AddSecondProject();
        await RunRound();
        await EndMembership(SecondProject);
        // One grant is missing in the first Project.
        Permissions(Crm).RemoveAll(item => item.Email == "member@nicon.vn");
        db.ProjectDriveAccessGrants.Remove(await Row(Member, Crm));
        await db.SaveChangesAsync();

        var position = await sync.RunAsync(new DriveAccessPosition(0, 0), TimeSpan.Zero);

        Assert.Equal(new DriveAccessPosition(ProjectId, 0), position);
        Assert.DoesNotContain("member@nicon.vn", Emails(Crm));
        Assert.Contains("member@nicon.vn", Emails(SecondCrm));

        position = await sync.RunAsync(position, TimeSpan.Zero);

        Assert.DoesNotContain("member@nicon.vn", Emails(SecondCrm));
        Assert.Contains("member@nicon.vn", Emails(Crm));
        Assert.Equal(new DriveAccessPosition(null, ProjectId), position);
        Assert.False((await sync.RunAsync(position, TimeSpan.Zero)).IsOpen);
    }

    [Fact]
    public async Task A_due_retry_behind_the_cursor_does_not_wait_for_the_next_round()
    {
        await AddSecondProject();
        await RunRound();
        await EndMembership(ProjectId);
        revokeFailure = new HttpRequestException("timeout");
        await RunRound();
        revokeFailure = null;
        var row = await Row(Member, Crm);
        row.NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();

        // Both phases are already past the first Project.
        await sync.RunAsync(new DriveAccessPosition(ProjectId, ProjectId), TimeSpan.Zero);

        Assert.DoesNotContain("member@nicon.vn", Emails(Crm));
    }

    [Fact]
    public async Task Due_revocations_of_every_project_come_before_a_retried_grant()
    {
        await AddSecondProject();
        await RunRound();
        // The first Project retries a grant, the second one a revoke.
        var retried = await Row(Member, Crm);
        retried.Status = DriveAccessStatus.Failed;
        retried.Error = DriveAccessReasons.Transient;
        retried.NextAttemptAt = DateTime.UtcNow.AddMinutes(-2);
        Permissions(Crm).RemoveAll(item => item.Email == "member@nicon.vn");
        var leaver = await Row(Member, SecondCrm);
        leaver.NextAttemptAt = DateTime.UtcNow.AddMinutes(-1);
        await EndMembership(SecondProject);
        var calls = new List<string>();
        drive.Setup(d => d.GrantReaderAsync(Crm, "member@nicon.vn", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                calls.Add("grant");
                return new DrivePermission("again", "user", "member@nicon.vn", "reader");
            });
        drive.Setup(d => d.RevokePermissionAsync(SecondCrm, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                calls.Add("revoke");
                Permissions(SecondCrm).RemoveAll(item => item.Email == "member@nicon.vn");
                return Task.CompletedTask;
            });

        await sync.RunAsync(new DriveAccessPosition(null, SecondProject), TimeSpan.FromMinutes(1));

        Assert.Equal(["revoke", "grant"], calls);
    }

    [Fact]
    public async Task A_due_revoke_is_not_left_behind_retries_that_use_up_the_pass()
    {
        await AddSecondProject();
        await RunRound();
        var retried = await Row(Member, Crm);
        retried.Status = DriveAccessStatus.Failed;
        retried.Error = DriveAccessReasons.Transient;
        retried.NextAttemptAt = DateTime.UtcNow.AddMinutes(-2);
        var leaver = await Row(Member, SecondCrm);
        leaver.NextAttemptAt = DateTime.UtcNow.AddMinutes(-1);
        await EndMembership(SecondProject);

        await sync.RunAsync(new DriveAccessPosition(0, 0), TimeSpan.Zero);

        Assert.DoesNotContain("member@nicon.vn", Emails(SecondCrm));
    }

    // FR-028: a pass waits while a file of the Project is being classified.
    [Fact]
    public async Task A_pass_waits_for_the_project_it_would_change()
    {
        var hold = await ProjectDriveAccessLock.AcquireAsync(ProjectId, default);
        var round = RunRound();

        Assert.NotSame(round, await Task.WhenAny(round, Task.Delay(200)));
        Assert.Empty(Emails(Crm));

        hold.Dispose();
        await round;
        Assert.NotEmpty(Emails(Crm));
    }

    // FR-032: one large Project may not use more than its pass.
    [Fact]
    public async Task A_large_project_is_granted_over_several_passes()
    {
        var position = new DriveAccessPosition(null, 0);
        var passes = 0;
        while (position.IsOpen)
        {
            var before = grants;
            position = await sync.RunAsync(position, TimeSpan.Zero);
            Assert.InRange(grants - before, 0, 1);
            Assert.True(++passes < 10);
        }

        Assert.Equal(["member@nicon.vn", "pm@nicon.vn"], Emails(Crm));
        Assert.Equal(["pm@nicon.vn"], Emails(Finance));
    }

    [Fact]
    public async Task A_project_that_fails_does_not_stop_the_others()
    {
        await AddSecondProject();
        await RunRound();
        // No permissions are set up for this user, so reading the first Project's access throws.
        db.Users.Add(new ApplicationUser
        {
            Id = 9,
            PhoneNumber = "0900000009",
            FullName = "Broken",
            Email = "broken@nicon.vn",
            PasswordHash = "x",
        });
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = ProjectId,
            UserId = 9,
            StartedAt = DateTime.UtcNow.AddDays(-1),
        });
        var due = await db.ProjectDriveAccessGrants.FirstAsync(row => row.OperationalProjectId == ProjectId);
        due.NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
        await EndMembership(SecondProject);

        await RunRound();

        Assert.DoesNotContain("member@nicon.vn", Emails(SecondCrm));
        Assert.False(await HasDueRow());
    }

    [Theory]
    // A sweep that is due starts again even while the last round is still granting.
    [InlineData(null, 5, true, false, 0, 5)]
    [InlineData(null, null, false, true, 0, 0)]
    [InlineData(null, 5, false, true, null, 5)]
    [InlineData(3, 5, true, true, 3, 5)]
    [InlineData(null, null, false, false, null, null)]
    public void A_round_starts_when_a_sweep_or_an_idle_retry_is_due(
        int? revoke, int? grant, bool sweepDue, bool retryDue, int? nextRevoke, int? nextGrant) =>
        Assert.Equal(new DriveAccessPosition(nextRevoke, nextGrant),
            new DriveAccessPosition(revoke, grant).Start(sweepDue, retryDue));

    private void AddFolder(ProjectDocumentCategory category, string id) => db.ProjectDriveFolders.Add(
        new ProjectDriveFolder { OperationalProjectId = ProjectId, Category = category, DriveFolderId = id });

    private static ProjectDocument Document(
        ProjectDocumentCategory category, ProjectDocumentSourceModule source, ProjectDocumentSyncStatus status) => new()
        {
            OperationalProjectId = ProjectId,
            Category = category,
            SourceModule = source,
            SyncStatus = status,
            OriginalFileName = "permit.pdf",
            ContentType = "application/pdf",
        };

    private List<DrivePermission> Permissions(string folder) =>
        permissions.TryGetValue(folder, out var list) ? list : permissions[folder] = [];

    private string[] Emails(string folder) => Permissions(folder).Select(item => item.Email!).Order().ToArray();

    private async Task<List<ProjectDriveAccessGrant>> Rows() => await db.ProjectDriveAccessGrants.ToListAsync();

    private async Task<ProjectDriveAccessGrant> Row(int userId, string folder) =>
        await db.ProjectDriveAccessGrants.SingleAsync(item => item.UserId == userId && item.DriveFolderId == folder);
}
