using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services.GoogleDrive;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services.HardDelete;

public sealed record ProjectHardDeletePlan(
    DeletionImpactResponse Impact,
    IReadOnlyList<HardDeleteItemDefinition> Items);

public interface IProjectHardDeletePlanService
{
    Task<ProjectHardDeletePlan?> ForDesignProjectAsync(int projectId, CancellationToken ct = default);
    Task<ProjectHardDeletePlan?> ForOperationalProjectAsync(int projectId, CancellationToken ct = default);
}

public sealed class ProjectHardDeletePlanService(
    AppDbContext db, IGoogleDriveAdapter drive, IGoogleDriveSettingsStore settingsStore,
    IHardDeleteFileService files) : IProjectHardDeletePlanService
{
    public async Task<ProjectHardDeletePlan?> ForDesignProjectAsync(
        int projectId, CancellationToken ct = default)
    {
        var impact = await DeletionImpactPlanner.ForDesignProjectAsync(db, projectId, ct);
        if (impact is null) return null;
        var references = await DeletionImpactPlanner.GetDesignManagedFileReferencesAsync(db, [projectId], ct);
        var documentIds = (await DesignDocumentScope.GetSidecarDocumentIdsAsync(db, projectId, ct)).ToList();
        var operationalProjectId = await db.DesignProjects.AsNoTracking()
            .Where(item => item.Id == projectId)
            .Select(item => item.OperationalProjectId)
            .SingleAsync(ct);
        if (operationalProjectId.HasValue && await db.DesignProjects.CountAsync(design =>
            design.OperationalProjectId == operationalProjectId, ct) == 1)
        {
            documentIds.AddRange(await db.ProjectDocuments.AsNoTracking()
                .Where(item => item.OperationalProjectId == operationalProjectId &&
                    item.SourceType == ProjectDocumentSourceType.ExistingManagedFile &&
                    item.DesiredOperation == ProjectDocumentDesiredOperation.Delete &&
                    item.SyncStatus != ProjectDocumentSyncStatus.Deleted)
                .Select(item => item.Id)
                .ToListAsync(ct));
        }
        return await BuildAsync(impact, documentIds, [], references, includeFolders: false, ct);
    }

    public async Task<ProjectHardDeletePlan?> ForOperationalProjectAsync(
        int projectId, CancellationToken ct = default)
    {
        var impact = await DeletionImpactPlanner.ForOperationalProjectAsync(db, projectId, ct);
        if (impact is null) return null;

        var projectDocuments = await db.ProjectDocuments.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId)
            .ToListAsync(ct);
        var designProjectIds = await db.DesignProjects.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId)
            .Select(item => item.Id)
            .ToListAsync(ct);
        var references = (await DeletionImpactPlanner.GetDesignManagedFileReferencesAsync(
            db, designProjectIds, ct))
            .Concat(await DeletionImpactPlanner.GetCompletionFileReferencesAsync(db, projectId, ct))
            .ToList();
        var designSidecarIds = await DesignDocumentScope.GetSidecarDocumentIdsAsync(
            db, designProjectIds, ct);
        var designSidecarIdSet = designSidecarIds.ToHashSet();
        // Files of acceptance, as-built, handover and complaint records carry the customer, yet they go with the Project.
        var completionRecords = references.Where(reference => reference.SourceEntityType is
                nameof(AcceptanceRecord) or nameof(AsBuiltDocument) or nameof(HandoverRecord) or nameof(ProjectComplaint))
            .Select(reference => $"{reference.SourceEntityType}:{reference.SourceRecordId}")
            .ToHashSet(StringComparer.Ordinal);
        bool IsCompletionDocument(ProjectDocument document) => document.SourceRecordId.HasValue &&
            completionRecords.Contains($"{document.SourceEntityType}:{document.SourceRecordId}");
        var preservedDocumentIds = projectDocuments
            .Where(item => IsIndependentCrmDocument(item) && !IsCompletionDocument(item) && !designSidecarIdSet.Contains(item.Id))
            .Select(item => item.Id)
            .ToList();
        var documentIds = projectDocuments
            .Where(item => !IsIndependentCrmDocument(item) || IsCompletionDocument(item))
            .Select(item => item.Id)
            .Concat(designSidecarIds)
            .Distinct()
            .ToList();
        return await BuildAsync(
            impact, documentIds, preservedDocumentIds, references, includeFolders: true, ct);
    }

    private async Task<ProjectHardDeletePlan> BuildAsync(
        DeletionImpactResponse impact,
        IReadOnlyCollection<long> documentIds,
        IReadOnlyCollection<long> preservedDocumentIds,
        IReadOnlyCollection<DeletionImpactPlanner.ManagedFileReference> designReferences,
        bool includeFolders,
        CancellationToken ct)
    {
        var identities = new List<string>();
        IReadOnlyList<HardDeleteItemDefinition> folderDeletes = [];
        var documents = await db.ProjectDocuments.AsNoTracking()
            .Where(item => documentIds.Contains(item.Id))
            .OrderBy(item => item.Id)
            .ToListAsync(ct);
        identities.AddRange((await db.ProjectDocuments.AsNoTracking()
                .Where(item => preservedDocumentIds.Contains(item.Id))
                .OrderBy(item => item.Id)
                .ToListAsync(ct))
            .Select(item => $"preserved:{DocumentIdentity(item)}"));
        identities.AddRange(designReferences.Select(reference => reference.Identifier));
        identities.AddRange(documents.Select(DocumentIdentity));
        var driveOptions = await settingsStore.GetRuntimeAsync(ct);
        identities.Add($"drive-delete-from-web:{driveOptions.DeleteDriveFilesOnWebDelete}");

        var referenceRecords = designReferences.Select(reference =>
                $"{reference.SourceEntityType}:{reference.SourceRecordId}")
            .ToHashSet(StringComparer.Ordinal);
        var directDocuments = documents.Where(document =>
                document.SyncStatus != ProjectDocumentSyncStatus.Deleted &&
                !(document.SourceEntityType is not null && document.SourceRecordId.HasValue &&
                    referenceRecords.Contains($"{document.SourceEntityType}:{document.SourceRecordId}")))
            .ToList();
        var localDeletes = new List<HardDeleteItemDefinition>();
        var blockedReferences = await PlanManagedFileDeletesAsync(designReferences, documentIds, localDeletes, ct);
        var deleteDriveFiles = driveOptions.DeleteDriveFilesOnWebDelete;
        var blockedDocuments = await PlanDocumentFileDeletesAsync(
            directDocuments, designReferences, documentIds, deleteDriveFiles, localDeletes, ct);
        // Locked PDFs are planned as file references above, so an upload in flight is checked here (FR-021).
        blockedDocuments = [.. blockedDocuments, .. documents.Where(document =>
            document.SourceSlot == LockedRecordPdfs.Slot &&
            document.SyncStatus == ProjectDocumentSyncStatus.Processing &&
            blockedDocuments.All(blocked => blocked.Id != document.Id))];
        var blockedSurveyMedia = includeFolders
            ? await PlanSurveyMediaDeletesAsync(
                impact.ResourceId, documentIds, deleteDriveFiles, localDeletes, identities, ct)
            : Array.Empty<SurveyMedia>();
        var blockers = blockedReferences.Select(reference => reference.Identifier)
            .Concat(blockedDocuments.Select(document => $"project-document:{document.Id}"))
            .Concat(blockedSurveyMedia.Select(media => $"survey-media:{media.Id}"))
            .ToList();
        var resolutionLinks = blockedReferences.Select(ManualResolutionLink)
            .Concat(blockedDocuments.Select(document => new DeletionImpactLinkResponse
            {
                Label = document.OriginalFileName,
                Url = $"/admin/operational-projects/{document.OperationalProjectId}#project-documents",
            }))
            .Concat(blockedSurveyMedia.Select(media => new DeletionImpactLinkResponse
            {
                Label = media.OriginalFileName,
                Url = $"/admin/surveys/{media.SurveyId}",
            }))
            .GroupBy(link => link.Url, StringComparer.Ordinal)
            .Select(group => group.First())
            .OrderBy(link => link.Url, StringComparer.Ordinal)
            .ToList();

        if (includeFolders)
        {
            identities.AddRange((await db.ProjectDriveFolders.AsNoTracking()
                .Where(item => item.OperationalProjectId == impact.ResourceId)
                .OrderBy(item => item.Id)
                .ToListAsync(ct))
                .Select(folder =>
                    $"preserved-folder:{folder.Id}:{folder.Category}:{folder.DriveFolderId}"));

            var bindings = await db.ProjectDriveFolders.AsNoTracking()
                .Where(item => item.OperationalProjectId == impact.ResourceId)
                .Select(item => item.DriveFolderId).ToListAsync(ct);
            if (bindings.Count > 0)
            {
                var folderImpact = impact.Items.Single(item => item.Key == "operations.driveFolders");
                if (!driveOptions.DeleteDriveFilesOnWebDelete)
                {
                    folderImpact.Action = DeletionImpactActions.Unlink;
                    folderImpact.Examples = ["Thư mục và tệp trên Google Drive được giữ nguyên theo cấu hình hiện tại."];
                }
                else
                {
                    try
                    {
                        var activeItems = await db.HardDeleteItems.AsNoTracking()
                            .Where(item => item.Operation.ResourceType == EntityTypes.OperationalProject &&
                                item.Operation.ResourceId == impact.ResourceId.ToString() &&
                                item.Operation.Status != HardDeleteOperationStatus.Completed &&
                                item.Operation.Status != HardDeleteOperationStatus.Cancelled &&
                                (item.Kind == HardDeleteItemKind.DriveFolder || item.Kind == HardDeleteItemKind.DriveFile))
                            .OrderBy(item => item.Sequence).ToListAsync(ct);
                        folderDeletes = activeItems.Count > 0
                            ? activeItems.Select(item => new HardDeleteItemDefinition(item.Kind,
                                item.ActionIdentifier, item.Sequence,
                                JsonSerializer.Deserialize<Dictionary<string, string>>(item.ExpectedAppPropertiesJson!)!,
                                item.ExpectedParentId)).ToList()
                            : await ProjectDriveDeletionPlanner.BuildAsync(impact.ResourceId,
                                bindings, drive, driveOptions, ct,
                                documents.Where(item => item.SourceSlot == LockedRecordPdfs.Slot ||
                                        item.SyncStatus == ProjectDocumentSyncStatus.Deleted &&
                                        item.DesiredOperation == ProjectDocumentDesiredOperation.None)
                                    .ToDictionary(item => ProjectDriveSyncProcessor.ReplicaKey(item.Id), item => item.Generation),
                                documents.Where(item => item.SourceSlot == LockedRecordPdfs.Slot)
                                    .Select(item => ProjectDriveSyncProcessor.ReplicaKey(item.Id)).ToHashSet());
                        impact.Items.Remove(folderImpact);
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        folderImpact.Action = DeletionImpactActions.Block;
                        folderImpact.ResolutionUrl = DeletionImpactResolutions.For(folderImpact.Key, impact.ResourceId);
                        folderImpact.Examples = ["Kết nối Drive và dọn nội dung thư mục tại phân hệ nguồn trước khi xóa dự án."];
                        identities.Add("drive-folders:verification-blocked");
                    }
                }
            }

            var surveyLinks = await db.Surveys.AsNoTracking()
                .Where(item => item.OperationalProjectId == impact.ResourceId && item.DriveFolderId != null)
                .Select(item => new DeletionImpactLinkResponse
                {
                    Label = item.Code,
                    Url = $"/admin/surveys/{item.Id}",
                })
                .ToListAsync(ct);
            SetResolutionLinks(impact, "operations.surveyDriveFolders", surveyLinks);
            // With the setting off, Drive is never touched, so a survey folder there cannot block the delete.
            var surveyFolderImpact = impact.Items.SingleOrDefault(item => item.Key == "operations.surveyDriveFolders");
            if (surveyFolderImpact is not null && !deleteDriveFiles)
                surveyFolderImpact.Action = DeletionImpactActions.Unlink;
        }

        var attachments = await db.OperationalProjectAssignmentAttachments.AsNoTracking()
            .Where(item => includeFolders
                ? item.Assignment.OperationalProjectId == impact.ResourceId
                : item.Assignment.AssigneeMember.DesignProjectId == impact.ResourceId)
            .OrderBy(item => item.Id).ToListAsync(ct);
        var attachmentIds = attachments.Select(item => item.Id).ToList();
        foreach (var attachment in attachments)
        {
            identities.Add($"assignment-file:{attachment.Id}:{attachment.AssignmentId}:{attachment.Path}:" +
                $"{attachment.DeletedAt?.Ticks}:{attachment.StorageDeletedAt?.Ticks}");
            if (attachment.StorageDeletedAt.HasValue) continue;
            try
            {
                var path = files.ValidateManagedPath(attachment.Path);
                if (!path.StartsWith("/files/business-documents/project-team/", StringComparison.Ordinal) ||
                    await db.OperationalProjectAssignmentAttachments.AsNoTracking().AnyAsync(item =>
                        !attachmentIds.Contains(item.Id) && item.StorageDeletedAt == null && item.Path == path, ct))
                    throw new HardDeleteFileException("shared_or_invalid_assignment_file", "Tệp công việc không thuộc riêng phạm vi đang xóa.");
                if (localDeletes.All(item => item.ActionIdentifier != path))
                    localDeletes.Add(new HardDeleteItemDefinition(HardDeleteItemKind.LocalFile, path, localDeletes.Count));
            }
            catch (HardDeleteFileException)
            {
                blockers.Add($"assignment-file:{attachment.Id}");
            }
        }
        if (includeFolders)
            await PlanSiteFileDeletesAsync(impact.ResourceId, localDeletes, identities, blockers, ct);
        var lastCopies = directDocuments.Where(document => document.SyncStatus == ProjectDocumentSyncStatus.Missing &&
                !string.IsNullOrWhiteSpace(document.LocalPath) && !blockedDocuments.Contains(document)).ToList();
        if (lastCopies.Count > 0)
            impact.Items.Add(new DeletionImpactItemResponse
            {
                Key = "operations.missingDriveDocuments",
                Action = DeletionImpactActions.Delete,
                Count = lastCopies.Count,
                Examples = lastCopies.Select(document => document.OriginalFileName).Take(3).ToList(),
            });
        var definitions = localDeletes.Concat(folderDeletes.Select(item =>
            item with { Sequence = item.Sequence + localDeletes.Count })).ToList();
        DeletionImpactPlanner.ApplyDurableFileEvidence(impact, identities, blockers, definitions);
        var blocker = impact.Items.SingleOrDefault(item => item.Key is
            "design.filesPendingCleanup" or "operations.pendingDocuments");
        if (blocker is not null)
            blocker.ResolutionLinks = resolutionLinks;
        return new ProjectHardDeletePlan(impact, definitions.Concat(
        [
            new HardDeleteItemDefinition(
                HardDeleteItemKind.DatabaseAggregate, "delete-database-aggregate", definitions.Count),
        ]).ToList());
    }

    /// <summary>
    /// Managed files of the dossier or Project go with it: each valid path becomes a local file delete
    /// (quarantined, then purged). A path that is invalid or still used outside the scope blocks the delete.
    /// </summary>
    private async Task<IReadOnlyList<DeletionImpactPlanner.ManagedFileReference>> PlanManagedFileDeletesAsync(
        IReadOnlyCollection<DeletionImpactPlanner.ManagedFileReference> references,
        IReadOnlyCollection<long> scopeDocumentIds,
        List<HardDeleteItemDefinition> localDeletes,
        CancellationToken ct)
    {
        var scopeDesignIds = ScopeDesignIds(references);
        var blocked = new List<DeletionImpactPlanner.ManagedFileReference>();
        foreach (var reference in references.OrderBy(item => item.Identifier, StringComparer.Ordinal))
        {
            var path = files.TryValidateManagedPath(reference.LocalPath);
            if (path is null || await IsUsedOutsideScopeAsync(path, scopeDocumentIds, scopeDesignIds, ct))
            {
                blocked.Add(reference);
                continue;
            }
            localDeletes.AddLocalFile(path);
        }
        return blocked;
    }

    private static List<int> ScopeDesignIds(
        IReadOnlyCollection<DeletionImpactPlanner.ManagedFileReference> references) => references
        .Where(reference => reference.SourceEntityType is nameof(BasicDesignDoc) or nameof(ShopDrawing))
        .Select(reference => reference.OwnerId)
        .Distinct()
        .ToList();

    /// <summary>
    /// The local file of a document goes with the Project when its Drive side needs nothing: it never reached Drive,
    /// it is gone from Drive, or the setting that deletes Drive files with the web record is off.
    /// A document in flight or in conflict,
    /// or with a Drive replica that the setting would delete, keeps blocking until it is removed at its source.
    /// </summary>
    private async Task<IReadOnlyList<ProjectDocument>> PlanDocumentFileDeletesAsync(
        IReadOnlyCollection<ProjectDocument> documents,
        IReadOnlyCollection<DeletionImpactPlanner.ManagedFileReference> references,
        IReadOnlyCollection<long> scopeDocumentIds,
        bool deleteDriveFiles,
        List<HardDeleteItemDefinition> localDeletes,
        CancellationToken ct)
    {
        var scopeDesignIds = ScopeDesignIds(references);
        var blocked = new List<ProjectDocument>();
        foreach (var document in documents)
        {
            if (!CanDeleteWithProject(document, deleteDriveFiles))
            {
                blocked.Add(document);
                continue;
            }
            // Sync purges the server copy of a manual upload, so only the row goes with the Project.
            if (string.IsNullOrWhiteSpace(document.LocalPath)) continue;
            var path = files.TryValidateManagedPath(document.LocalPath);
            if (path is null || await IsUsedOutsideScopeAsync(path, scopeDocumentIds, scopeDesignIds, ct))
            {
                blocked.Add(document);
                continue;
            }
            localDeletes.AddLocalFile(path);
        }
        return blocked;
    }

    private static bool CanDeleteWithProject(ProjectDocument document, bool deleteDriveFiles) =>
        document.SyncStatus switch
        {
            // The PDF of a locked record goes with the Project, as it does with the record itself (FR-021).
            not ProjectDocumentSyncStatus.Processing when document.SourceSlot == LockedRecordPdfs.Slot => true,
            ProjectDocumentSyncStatus.Pending or ProjectDocumentSyncStatus.Failed =>
                !deleteDriveFiles || string.IsNullOrEmpty(document.DriveFileId),
            ProjectDocumentSyncStatus.Synced or ProjectDocumentSyncStatus.Damaged => !deleteDriveFiles,
            // Nothing is left on Drive, and a Drive delete that finds no file counts as done.
            ProjectDocumentSyncStatus.Missing => true,
            _ => false,
        };

    /// <summary>
    /// Survey files go with their surveys. A file that is syncing, has a Drive replica that the setting would
    /// delete, sits outside the managed roots or is used elsewhere stays and blocks.
    /// </summary>
    private async Task<IReadOnlyList<SurveyMedia>> PlanSurveyMediaDeletesAsync(
        int projectId,
        IReadOnlyCollection<long> scopeDocumentIds,
        bool deleteDriveFiles,
        List<HardDeleteItemDefinition> localDeletes,
        List<string> identities,
        CancellationToken ct)
    {
        var mediaItems = await db.SurveyMedia.AsNoTracking()
            .Where(item => item.Survey.OperationalProjectId == projectId)
            .OrderBy(item => item.Id)
            .ToListAsync(ct);
        // A file that is gone from Drive keeps its DriveFileId, but there is no replica left to delete.
        var missingMediaIds = (await db.ProjectDocuments.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId && item.SourceEntityType == EntityTypes.SurveyMedia &&
                item.SourceRecordId.HasValue && item.SyncStatus == ProjectDocumentSyncStatus.Missing)
            .Select(item => item.SourceRecordId!.Value).ToListAsync(ct)).ToHashSet();
        var blocked = new List<SurveyMedia>();
        foreach (var media in mediaItems)
        {
            identities.Add($"survey-media:{media.Id}:{media.RelativePath}:{media.SyncStatus}:{media.DriveFileId}");
            var path = files.TryValidateManagedPath(media.RelativePath);
            var driveReplicaBlocks = deleteDriveFiles && !string.IsNullOrEmpty(media.DriveFileId) &&
                !missingMediaIds.Contains(media.Id);
            if (path is null || media.SyncStatus == SurveyMediaSyncStatus.Processing || driveReplicaBlocks ||
                await IsUsedOutsideScopeAsync(path, scopeDocumentIds, [], ct))
            {
                blocked.Add(media);
                continue;
            }
            localDeletes.AddLocalFile(path);
        }
        return blocked;
    }

    private async Task<bool> IsUsedOutsideScopeAsync(
        string path,
        IReadOnlyCollection<long> scopeDocumentIds,
        IReadOnlyCollection<int> scopeDesignIds,
        CancellationToken ct) =>
        await db.ProjectDocuments.AsNoTracking()
            .AnyAsync(item => item.LocalPath == path && !scopeDocumentIds.Contains(item.Id), ct) ||
        await db.BasicDesignDocs.AsNoTracking()
            .AnyAsync(item => item.FilePath == path && !scopeDesignIds.Contains(item.DesignProjectId), ct) ||
        await db.ShopDrawings.AsNoTracking()
            .AnyAsync(item => item.FilePath == path && !scopeDesignIds.Contains(item.DesignProjectId), ct);

    private static void SetResolutionLinks(
        DeletionImpactResponse impact,
        string key,
        IReadOnlyCollection<DeletionImpactLinkResponse> links)
    {
        var item = impact.Items.SingleOrDefault(candidate => candidate.Key == key);
        if (item is not null) item.ResolutionLinks = links.ToList();
    }

    private const string SiteSubmittalFolder = "/files/business-documents/site-submittals/";
    private const string MaterialSampleFolder = "/files/business-documents/material-samples/";

    /// <summary>
    /// Shop drawing submissions and material sample slips own their files on local disk, so they are deleted like
    /// assignment attachments; a sample file also filed as a Project document is planned once. A path that is outside its folder or shared with a record outside the Project
    /// blocks the delete and shows in the pending files.
    /// </summary>
    private async Task PlanSiteFileDeletesAsync(
        int projectId, List<HardDeleteItemDefinition> localDeletes, List<string> identities, List<string> blockers,
        CancellationToken ct)
    {
        var submissions = await db.SiteSubmittalSubmissions.AsNoTracking()
            .Where(item => item.SiteSubmittal.OperationalProjectId == projectId)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.FilePath, item.ApprovedFilePath }).ToListAsync(ct);
        var sampleFiles = await db.MaterialSampleFiles.AsNoTracking()
            .Where(item => item.Round.MaterialSample.OperationalProjectId == projectId)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.FilePath }).ToListAsync(ct);
        var sampleRounds = await db.MaterialSampleRounds.AsNoTracking()
            .Where(item => item.MaterialSample.OperationalProjectId == projectId && item.ConfirmationFilePath != null)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.ConfirmationFilePath }).ToListAsync(ct);

        var planned = submissions.Select(item => ("site-submittal-file", item.Id, "file", item.FilePath, SiteSubmittalFolder))
            .Concat(submissions.Where(item => item.ApprovedFilePath != null)
                .Select(item => ("site-submittal-file", item.Id, "approved", item.ApprovedFilePath!, SiteSubmittalFolder)))
            .Concat(sampleFiles.Select(item => ("material-sample-file", item.Id, "file", item.FilePath, MaterialSampleFolder)))
            .Concat(sampleRounds.Select(item => ("material-sample-file", item.Id, "confirmation", item.ConfirmationFilePath!, MaterialSampleFolder)))
            .ToList();
        var paths = planned.Select(item => item.Item4).ToList();
        var sharedPaths = (await db.SiteSubmittalSubmissions.AsNoTracking()
                .Where(item => item.SiteSubmittal.OperationalProjectId != projectId &&
                    (paths.Contains(item.FilePath) || item.ApprovedFilePath != null && paths.Contains(item.ApprovedFilePath)))
                .Select(item => new[] { item.FilePath, item.ApprovedFilePath }).ToListAsync(ct))
            .Concat(await db.MaterialSampleFiles.AsNoTracking()
                .Where(item => item.Round.MaterialSample.OperationalProjectId != projectId && paths.Contains(item.FilePath))
                .Select(item => new[] { item.FilePath, (string?)null }).ToListAsync(ct))
            .Concat(await db.MaterialSampleRounds.AsNoTracking()
                .Where(item => item.MaterialSample.OperationalProjectId != projectId &&
                    item.ConfirmationFilePath != null && paths.Contains(item.ConfirmationFilePath))
                .Select(item => new[] { item.ConfirmationFilePath, (string?)null }).ToListAsync(ct))
            .SelectMany(item => item).Where(item => item != null).ToHashSet(StringComparer.Ordinal);

        foreach (var (kind, id, slot, filePath, folder) in planned)
        {
            identities.Add($"{kind}:{id}:{slot}:{filePath}");
            try
            {
                var path = files.ValidateManagedPath(filePath);
                if (!path.StartsWith(folder, StringComparison.Ordinal) || sharedPaths.Contains(filePath))
                    throw new HardDeleteFileException("shared_or_invalid_site_file", "Tệp không thuộc riêng phạm vi đang xóa.");
                if (localDeletes.All(item => item.ActionIdentifier != path))
                    localDeletes.Add(new HardDeleteItemDefinition(HardDeleteItemKind.LocalFile, path, localDeletes.Count));
            }
            catch (HardDeleteFileException)
            {
                blockers.Add($"{kind}:{id}");
            }
        }
    }

    private static DeletionImpactLinkResponse ManualResolutionLink(
        DeletionImpactPlanner.ManagedFileReference reference) => new()
        {
            Label = reference.Label,
            Url = reference.SourceEntityType switch
            {
                nameof(BasicDesignDoc) =>
                    $"/admin/design-projects/{reference.OwnerId}?tab=basic&documentId={reference.SourceRecordId}",
                nameof(ShopDrawing) =>
                    $"/admin/design-projects/{reference.OwnerId}?tab=shop&documentId={reference.SourceRecordId}",
                nameof(PermitChecklistItem) => $"/admin/permits?designProjectId={reference.OwnerId}",
                nameof(AcceptanceRecord) => $"/admin/construction/acceptance?projectId={reference.OwnerId}",
                nameof(AsBuiltDocument) => $"/admin/construction/asbuilt?projectId={reference.OwnerId}",
                nameof(HandoverRecord) => $"/admin/construction/handover?projectId={reference.OwnerId}",
                nameof(ProjectComplaint) => ProjectComplaintService.LinkPath((int)reference.SourceRecordId),
                _ => $"/admin/design-projects/{reference.OwnerId}?tab=docs",
            },
        };

    // Survey files carry the customer, yet their surveys belong to the Project, so they are not independent CRM files.
    private static bool IsIndependentCrmDocument(ProjectDocument document) =>
        document.SourceModule != ProjectDocumentSourceModule.Survey &&
        (document.SourceModule == ProjectDocumentSourceModule.Crm ||
         document.CustomerId.HasValue ||
         document.ContractId.HasValue ||
         document.SourceEntityType is nameof(QuoteDocument) or nameof(ContractAttachment) or
             nameof(ContractAppendix));

    private static string DocumentIdentity(ProjectDocument document) => string.Join(':',
        "document", document.Id, document.OperationalProjectId, document.SourceModule,
        document.SourceType, document.SourceEntityType, document.SourceSlot,
        document.SourceRecordId, document.LocalPath, document.Origin, document.Generation,
        document.SyncStatus, document.DesiredOperation, document.ConflictState,
        document.DriveFileId, document.DriveFolderId);

}

internal static class DesignDocumentScope
{
    public static async Task<IReadOnlyList<long>> GetSidecarDocumentIdsAsync(
        AppDbContext db, int designProjectId, CancellationToken ct) =>
        await GetSidecarDocumentIdsAsync(db, [designProjectId], ct);

    public static async Task<IReadOnlyList<long>> GetSidecarDocumentIdsAsync(
        AppDbContext db, IReadOnlyCollection<int> designProjectIds, CancellationToken ct)
    {
        var references = await DeletionImpactPlanner.GetDesignManagedFileReferencesAsync(
            db, designProjectIds, ct);
        var referenceRecords = references.Select(reference =>
            $"{reference.SourceEntityType}:{reference.SourceRecordId}")
            .ToHashSet(StringComparer.Ordinal);
        var ownedDocumentIds = await db.ProjectDocuments.AsNoTracking().Where(document =>
            document.SourceModule == ProjectDocumentSourceModule.Design &&
            (document.SourceEntityType == nameof(ConceptOption) && db.ConceptOptions.Any(source =>
                source.Id == document.SourceRecordId && designProjectIds.Contains(source.DesignProjectId)) ||
             document.SourceEntityType == nameof(BasicDesignDoc) && db.BasicDesignDocs.Any(source =>
                source.Id == document.SourceRecordId && designProjectIds.Contains(source.DesignProjectId)) ||
             document.SourceEntityType == nameof(ShopDrawing) && db.ShopDrawings.Any(source =>
                source.Id == document.SourceRecordId && designProjectIds.Contains(source.DesignProjectId))))
            .Select(document => document.Id).ToListAsync(ct);
        if (referenceRecords.Count == 0) return ownedDocumentIds;
        var candidates = await db.ProjectDocuments.AsNoTracking()
            .Where(item => item.SourceEntityType != null && item.SourceRecordId.HasValue)
            .Select(item => new
            {
                item.Id,
                item.SourceEntityType,
                item.SourceRecordId,
            })
            .ToListAsync(ct);
        return candidates.Where(item => referenceRecords.Contains(
            $"{item.SourceEntityType}:{item.SourceRecordId!.Value}"))
            .Select(item => item.Id)
            .Concat(ownedDocumentIds).Distinct()
            .ToList();
    }
}

public sealed class DesignProjectHardDeleteHandler(
    AppDbContext db,
    IProjectHardDeletePlanService plans,
    IProjectDocumentStagingService projectDocuments,
    IPermissionService permissions,
    IProjectAccessService projectAccess) : IHardDeleteResourceHandler
{
    public string ResourceType => EntityTypes.DesignProject;

    public async Task AuthorizeAsync(HardDeleteResourceContext context, CancellationToken ct = default)
    {
        if (!int.TryParse(context.ResourceId, NumberStyles.None, CultureInfo.InvariantCulture, out var projectId) ||
            !int.TryParse(context.RequestedBy, NumberStyles.None, CultureInfo.InvariantCulture, out var requestedBy))
            throw new HardDeleteAuthorizationException("Thông tin phân quyền tác vụ xóa không hợp lệ.");
        if (!await permissions.HasAsync(requestedBy, "design.projects.manage", ct))
            throw ProjectAuthorizationChanged();
        var exists = await db.DesignProjects.AsNoTracking().AnyAsync(item => item.Id == projectId, ct);
        if (!exists || !await projectAccess.CanHardDeleteDesignProjectAsync(requestedBy, projectId, ct))
            throw ProjectAuthorizationChanged();
        await RequireRecordDeletionPermissionAsync(db, permissions,
            db.DesignProjects.Where(item => item.Id == projectId).Select(item => item.Id), requestedBy, ct);
        var current = await plans.ForDesignProjectAsync(projectId, ct)
            ?? throw PlanChanged();
        EnsurePlan(context.PlanToken, current.Impact.PlanToken);
    }

    public async Task FinalizeAsync(HardDeleteResourceContext context, CancellationToken ct = default)
    {
        if (!int.TryParse(context.ResourceId, NumberStyles.None, CultureInfo.InvariantCulture, out var projectId) ||
            !int.TryParse(context.RequestedBy, NumberStyles.None, CultureInfo.InvariantCulture, out var userId))
            throw new HardDeleteOperationException("invalid_resource_context", "Thông tin tác vụ xóa không hợp lệ.");
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct)
            : null;
        var project = await db.DesignProjects.SingleOrDefaultAsync(item => item.Id == projectId, ct);
        if (project is null)
        {
            if (transaction is not null) await transaction.CommitAsync(ct);
            return;
        }
        var current = await plans.ForDesignProjectAsync(projectId, ct)
            ?? throw new HardDeleteOperationException("resource_not_found", "Không tìm thấy Dự án thiết kế.");
        EnsurePlan(context.PlanToken, current.Impact.PlanToken);
        try
        {
            await AggregateDeletionService.DeleteDesignProjectsAsync(
                db, [projectId], projectDocuments, userId, ct, stageExternalDeletes: false);
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch
        {
            if (transaction is not null) await transaction.RollbackAsync(CancellationToken.None);
            DetachRolledBackDomainEntries(db);
            throw;
        }
    }

    internal static void EnsurePlan(string stored, string current)
    {
        if (!string.Equals(stored, current, StringComparison.Ordinal))
            throw new DeletionPlanChangedException(
                "Dữ liệu liên quan đã thay đổi. Vui lòng xem lại danh sách ảnh hưởng trước khi xoá.");
    }

    internal static async Task RequireRecordDeletionPermissionAsync(
        AppDbContext db, IPermissionService permissions, IQueryable<int> designProjectIds,
        int userId, CancellationToken ct)
    {
        if (await LacksRecordDeletionPermissionAsync(db, permissions, designProjectIds, userId, ct))
            throw new HardDeleteAuthorizationException("Xóa dự án chứa hồ sơ Thiết kế cần quyền xóa vĩnh viễn hồ sơ Thiết kế.");
    }

    /// <summary>True when the dossiers hold design records and the user may not delete them.</summary>
    internal static async Task<bool> LacksRecordDeletionPermissionAsync(
        AppDbContext db, IPermissionService permissions, IQueryable<int> designProjectIds,
        int userId, CancellationToken ct)
    {
        if (await permissions.HasAsync(userId, "design.records.hard-delete", ct)) return false;
        // Deleting a parent must not bypass the stricter child-dossier gate.
        return await db.ConceptOptions.AnyAsync(item => designProjectIds.Contains(item.DesignProjectId), ct) ||
            await db.BasicDesignDocs.AnyAsync(item => designProjectIds.Contains(item.DesignProjectId), ct) ||
            await db.ShopDrawings.AnyAsync(item => designProjectIds.Contains(item.DesignProjectId), ct) ||
            await db.IfcReleases.AnyAsync(item => designProjectIds.Contains(item.DesignProjectId), ct);
    }

    internal static void DetachRolledBackDomainEntries(AppDbContext db)
    {
        foreach (var entry in db.ChangeTracker.Entries().Where(entry =>
            entry.Entity is not HardDeleteOperation && entry.Entity is not HardDeleteItem).ToList())
        {
            entry.State = EntityState.Detached;
        }
    }

    private static HardDeleteAuthorizationException ProjectAuthorizationChanged() =>
        new("Quyền xóa dự án hoặc phạm vi dự án đã thay đổi. Cần người có thẩm quyền xem xét tác vụ.");

    private static DeletionPlanChangedException PlanChanged() =>
        new("Dữ liệu liên quan đã thay đổi. Vui lòng xem lại danh sách ảnh hưởng trước khi xoá.");
}

public sealed class OperationalProjectHardDeleteHandler(
    AppDbContext db,
    IProjectHardDeletePlanService plans,
    IProjectDocumentStagingService projectDocuments,
    IPermissionService permissions) : IHardDeleteResourceHandler
{
    public string ResourceType => EntityTypes.OperationalProject;

    public async Task AuthorizeAsync(HardDeleteResourceContext context, CancellationToken ct = default)
    {
        if (!int.TryParse(context.ResourceId, NumberStyles.None, CultureInfo.InvariantCulture, out var projectId) ||
            !int.TryParse(context.RequestedBy, NumberStyles.None, CultureInfo.InvariantCulture, out var requestedBy))
            throw new HardDeleteAuthorizationException("Thông tin phân quyền tác vụ xóa không hợp lệ.");
        // One permission decides: it holds for every project, whoever manages or created it.
        if (!await permissions.HasAsync(requestedBy, "operations.projects.delete", ct) ||
            !await db.OperationalProjects.AsNoTracking().AnyAsync(project => project.Id == projectId, ct))
            throw ProjectAuthorizationChanged();
        await DesignProjectHardDeleteHandler.RequireRecordDeletionPermissionAsync(db, permissions,
            db.DesignProjects.Where(item => item.OperationalProjectId == projectId).Select(item => item.Id), requestedBy, ct);
        var current = await plans.ForOperationalProjectAsync(projectId, ct)
            ?? throw PlanChanged();
        DesignProjectHardDeleteHandler.EnsurePlan(context.PlanToken, current.Impact.PlanToken);
    }

    public async Task FinalizeAsync(HardDeleteResourceContext context, CancellationToken ct = default)
    {
        if (!int.TryParse(context.ResourceId, NumberStyles.None, CultureInfo.InvariantCulture, out var projectId) ||
            !int.TryParse(context.RequestedBy, NumberStyles.None, CultureInfo.InvariantCulture, out var userId))
            throw new HardDeleteOperationException("invalid_resource_context", "Thông tin tác vụ xóa không hợp lệ.");
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct)
            : null;
        var project = await db.OperationalProjects.SingleOrDefaultAsync(item => item.Id == projectId, ct);
        if (project is null)
        {
            if (transaction is not null) await transaction.CommitAsync(ct);
            return;
        }
        var current = await plans.ForOperationalProjectAsync(projectId, ct)
            ?? throw new HardDeleteOperationException("resource_not_found", "Không tìm thấy Dự án.");
        DesignProjectHardDeleteHandler.EnsurePlan(context.PlanToken, current.Impact.PlanToken);
        try
        {
            await AggregateDeletionService.DeleteOperationalProjectAsync(
                db, project, projectDocuments, userId, ct, stageExternalDeletes: false);
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch
        {
            if (transaction is not null) await transaction.RollbackAsync(CancellationToken.None);
            DesignProjectHardDeleteHandler.DetachRolledBackDomainEntries(db);
            throw;
        }
    }

    private static HardDeleteAuthorizationException ProjectAuthorizationChanged() =>
        new("Quyền xóa dự án hoặc phạm vi dự án đã thay đổi. Cần người có thẩm quyền xem xét tác vụ.");

    private static DeletionPlanChangedException PlanChanged() =>
        new("Dữ liệu liên quan đã thay đổi. Vui lòng xem lại danh sách ảnh hưởng trước khi xoá.");
}
