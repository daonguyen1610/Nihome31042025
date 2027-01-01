using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class DesignReviewsControllerTests : IntegrationTestBase
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DocumentList_DesignViewerCanReadOnlyWithinTheirScope(bool structureOnly)
    {
        var fixture = await CreateFixtureAsync();
        var (phone, rootId, structuralDocumentId, architecturalDocumentId) = await WithDbAsync(async db =>
        {
            var project = await db.DesignProjects.SingleAsync(item => item.Id == fixture.DesignProjectId);
            var original = await UserAsync(db, "DESIGN_MANAGER");
            var role = new NihomeBackend.Models.Rbac.Role
            {
                Code = $"NIC-DESIGN-{Guid.NewGuid():N}",
                Name = "Design dossier viewer",
                IsActive = true,
            };
            role.RolePermissions.Add(new NihomeBackend.Models.Rbac.RolePermission
            {
                PermissionId = await db.Permissions.Where(item => item.Module == "design.projects" && item.Action == "view")
                    .Select(item => item.Id).SingleAsync(),
            });
            var viewer = new ApplicationUser
            {
                PhoneNumber = $"098{Random.Shared.Next(1000000, 9999999)}",
                FullName = "Design dossier viewer",
                Email = $"design-{Guid.NewGuid():N}@example.test",
                PasswordHash = original.PasswordHash,
                RoleEntity = role,
                Role = UserRole.USER,
                IsActive = true,
            };
            db.Add(viewer);
            await db.SaveChangesAsync();
            var operationalId = project.OperationalProjectId!.Value;
            if (!structureOnly)
            {
                project.DesignLeadUserId = viewer.Id;
                await db.SaveChangesAsync();
                return (viewer.PhoneNumber, operationalId, 0L, 0L);
            }
            var member = Member(operationalId, viewer.Id, original.Id, "Structural engineer");
            member.DesignProjectId = project.Id;
            member.Roles.Add(new OperationalProjectMemberRole
            {
                RoleCode = ProjectTeamRoleCode.StructuralEngineer,
                Scope = ProjectRoleScope.Discipline,
                ScopeValue = "structure",
                StartedAt = member.StartedAt,
            });
            db.OperationalProjectMembers.Add(member);
            var docs = new List<ProjectDocument>();
            foreach (var discipline in new[] { "structure", "architecture" })
            {
                var record = new BasicDesignDoc
                {
                    DesignProjectId = project.Id,
                    DisciplineCode = discipline,
                    DocumentCode = UniqueSlug("BD"),
                    Title = discipline,
                    CreatedByUserId = original.Id,
                    UpdatedByUserId = original.Id,
                };
                db.BasicDesignDocs.Add(record);
                await db.SaveChangesAsync();
                var document = new ProjectDocument
                {
                    OperationalProjectId = operationalId,
                    Category = ProjectDocumentCategory.DesignBasic,
                    SourceModule = ProjectDocumentSourceModule.Design,
                    SourceEntityType = nameof(BasicDesignDoc),
                    SourceRecordId = record.Id,
                    OriginalFileName = $"{discipline}.pdf",
                    LocalPath = $"/files/project-documents/{discipline}.pdf",
                    ContentType = "application/pdf",
                    Sha256 = new string('f', 64),
                    SyncStatus = ProjectDocumentSyncStatus.Synced,
                    CreatedByUserId = original.Id,
                    UpdatedByUserId = original.Id,
                };
                db.ProjectDocuments.Add(document);
                docs.Add(document);
            }
            await db.SaveChangesAsync();
            return (viewer.PhoneNumber, operationalId, docs[0].Id, docs[1].Id);
        });
        await AuthTestHelper.AuthenticateAsync(Client,
            client => AuthTestHelper.LoginAsync(client, phone, TestDataSeeder.DefaultPassword));

        var path = $"/api/operational-projects/{rootId}/documents";
        using var unscoped = await Client.GetAsync(path);
        if (structureOnly)
        {
            unscoped.StatusCode.Should().Be(HttpStatusCode.OK);
            (await ReadJsonAsync(unscoped)).EnumerateArray().Select(item => item.GetProperty("id").GetInt64())
                .Should().BeEquivalentTo(new[] { structuralDocumentId });
            using var outsideDiscipline = await Client.GetAsync($"{path}/{architecturalDocumentId}/content");
            outsideDiscipline.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
        else
        {
            unscoped.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        using var scoped = await Client.GetAsync($"{path}?designProjectId={fixture.DesignProjectId}");
        scoped.StatusCode.Should().Be(HttpStatusCode.OK);
        var expected = structureOnly
            ? new[] { structuralDocumentId }
            : new[] { fixture.DocumentId, fixture.PerspectiveDocumentId, fixture.AcceptanceDocumentId };
        (await ReadJsonAsync(scoped)).EnumerateArray().Select(item => item.GetProperty("id").GetInt64())
            .Should().BeEquivalentTo(expected);
        var mismatched = $"/api/operational-projects/{int.MaxValue}/documents?designProjectId={fixture.DesignProjectId}";
        (await Client.GetAsync(mismatched)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("ClientChangesRequested")]
    [InlineData("Rejected")]
    public async Task CompleteConceptStage_RecordsCustomerEvidenceAndRequiresANewRevision(string decision)
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));
        var route = $"/api/design-projects/{fixture.DesignProjectId}/reviews/complete-stage";
        var preview = await ReadJsonAsync(await Client.GetAsync($"{route}?stage=Concept"));
        preview.GetProperty("conceptRevisionId").GetInt32().Should().Be(fixture.ConceptRevisionId);
        var missingChannel = await SendWithKeyAsync(HttpMethod.Post, route, new
        {
            stage = "Concept",
            decision,
            conceptRevisionId = fixture.ConceptRevisionId,
            files = preview.GetProperty("files"),
            reason = "Điều chỉnh lối vào",
            clientDecisionSpeaker = "Trần Minh",
            clientDecisionStatedOn = "2026-10-21",
        });
        missingChannel.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(missingChannel)).GetProperty("field").GetString().Should().Be("clientDecisionChannel");

        var accepted = await SendWithKeyAsync(HttpMethod.Post, route, new
        {
            stage = "Concept",
            decision,
            conceptRevisionId = fixture.ConceptRevisionId,
            files = preview.GetProperty("files"),
            reason = "Điều chỉnh lối vào",
            clientDecisionSpeaker = "Trần Minh",
            clientDecisionChannel = "Họp",
            clientDecisionStatedOn = "2026-10-21",
            clientDecisionEvidenceSource = "Biên bản họp",
        });
        accepted.StatusCode.Should().Be(HttpStatusCode.OK, await accepted.Content.ReadAsStringAsync());
        var review = await WithDbAsync(db => db.DesignReviews.AsNoTracking()
            .Include(item => item.ConceptRevision).SingleAsync(item => item.DesignProjectId == fixture.DesignProjectId));
        review.ClientDecisionNote.Should().Be("Điều chỉnh lối vào");
        review.ClientDecisionSpeaker.Should().Be("Trần Minh");
        review.ClientDecisionChannel.Should().Be("Họp");
        review.ClientDecisionStatedOn.Should().Be(new DateOnly(2026, 10, 21));
        review.ClientDecisionEvidenceSource.Should().Be("Biên bản họp");
        review.ConceptRevision!.FrozenAt.Should().NotBeNull();
        review.InternalSubmittedAt.Should().BeNull();
        var refreshed = await ReadJsonAsync(await Client.GetAsync($"{route}?stage=Concept"));
        refreshed.GetProperty("missingItems").EnumerateArray()
            .Should().Contain(item => item.GetProperty("code").GetString() == "newRevision");
    }

    [Fact]
    public async Task CompleteStage_NullFileEntry_RejectsTheRequestWithoutFreezingTheRevision()
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));
        using var response = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews/complete-stage", new
            {
                stage = "Concept",
                conceptRevisionId = fixture.ConceptRevisionId,
                decision = "Rejected",
                files = new object?[] { null },
            });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
        (await ReadJsonAsync(response)).GetProperty("field").GetString().Should().Be("files");
        (await WithDbAsync(db => db.DesignReviews.AnyAsync(item => item.DesignProjectId == fixture.DesignProjectId)))
            .Should().BeFalse();
        (await WithDbAsync(db => db.ConceptRevisions.Where(item => item.Id == fixture.ConceptRevisionId)
            .Select(item => item.FrozenAt).SingleAsync())).Should().BeNull();
    }

    [Fact]
    public async Task AdvanceOnly_ReusesFrozenConceptDespiteLaterReviewOfAnotherOptionAndChecksSnapshot()
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:DESIGN"));
        var userId = UserIdOf(Client);
        var acceptedId = await WithDbAsync(async db =>
        {
            var option = await db.ConceptOptions.SingleAsync(item => item.Id == fixture.ConceptOptionId);
            option.Status = ConceptOptionStatus.PresentedToClient;
            var revision = await db.ConceptRevisions.SingleAsync(item => item.Id == fixture.ConceptRevisionId);
            revision.FrozenAt = DateTime.UtcNow;
            var files = await db.ProjectDocuments.Where(item =>
                item.Id == fixture.DocumentId || item.Id == fixture.PerspectiveDocumentId).ToListAsync();
            var accepted = new DesignReview
            {
                DesignProjectId = fixture.DesignProjectId,
                ConceptRevisionId = revision.Id,
                Stage = DesignReviewStage.Concept,
                Status = DesignReviewStatus.ClientApproved,
                RevisionNumber = 1,
                DesignManagerUserId = userId,
                Title = "Accepted R00",
                ClientAcceptanceDocumentId = fixture.AcceptanceDocumentId,
                ClientAcceptanceSignedBy = "Client",
                ClientAcceptanceSignedAt = DateTime.UtcNow.AddDays(-1),
                Documents = files.Select(file => new DesignReviewDocument
                {
                    ProjectDocumentId = file.Id,
                    SourceRecordIdSnapshot = option.Id,
                    SourceEntityTypeSnapshot = nameof(ConceptOption),
                    Sha256Snapshot = file.Sha256,
                }).ToList(),
            };
            var otherRev = new ConceptRevision
            {
                ConceptOption = new ConceptOption { DesignProjectId = fixture.DesignProjectId, Name = "Other option" },
            };
            db.DesignReviews.AddRange(accepted, new DesignReview
            {
                DesignProjectId = fixture.DesignProjectId,
                ConceptRevision = otherRev,
                Stage = DesignReviewStage.Concept,
                Status = DesignReviewStatus.Rejected,
                RevisionNumber = 2,
                DesignManagerUserId = userId,
                Title = "Later rejection on another option",
            });
            await db.SaveChangesAsync();
            return accepted.Id;
        });
        var path = $"/api/design-projects/{fixture.DesignProjectId}/reviews/complete-stage";
        var preview = await ReadJsonAsync(await Client.GetAsync($"{path}?stage=Concept&conceptOptionId={fixture.ConceptOptionId}"));
        preview.GetProperty("reusableReview").GetProperty("id").GetInt32().Should().Be(acceptedId);
        var payload = new
        {
            stage = "Concept",
            decision = "AdvanceOnly",
            conceptRevisionId = fixture.ConceptRevisionId,
            latestNonDraftReviewId = acceptedId,
            files = preview.GetProperty("files"),
        };
        var oldHash = await WithDbAsync(async db =>
        {
            var file = await db.ProjectDocuments.SingleAsync(item => item.Id == fixture.DocumentId);
            var hash = file.Sha256;
            file.Sha256 = new string('c', 64);
            await db.SaveChangesAsync();
            return hash;
        });
        using var changed = await SendWithKeyAsync(HttpMethod.Post, path, payload);
        changed.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJsonAsync(changed)).GetProperty("code").GetString().Should().Be("DESIGN_STAGE_FILES_CHANGED");
        await WithDbAsync(async db =>
        {
            var file = await db.ProjectDocuments.SingleAsync(item => item.Id == fixture.DocumentId);
            file.Sha256 = oldHash;
            await db.SaveChangesAsync();
        });

        var key = Guid.NewGuid().ToString("N");
        using var advanced = await SendWithKeyAsync(HttpMethod.Post, path, payload, key);
        advanced.StatusCode.Should().Be(HttpStatusCode.OK, await advanced.Content.ReadAsStringAsync());
        var body = await ReadJsonAsync(advanced);
        body.GetProperty("reusedReview").GetBoolean().Should().BeTrue();
        body.GetProperty("currentStage").GetString().Should().Be("BasicDesign");
        using var replay = await SendWithKeyAsync(HttpMethod.Post, path, payload, key);
        replay.Headers.GetValues("Idempotency-Replayed").Should().Contain("true");
        (await WithDbAsync(db => db.DesignReviews.CountAsync(item => item.DesignProjectId == fixture.DesignProjectId)))
            .Should().Be(2);
    }

    [Theory]
    [InlineData(DesignReviewStatus.InternalReview)]
    [InlineData(DesignReviewStatus.ReadyForClient)]
    [InlineData(DesignReviewStatus.SubmittedToClient)]
    public async Task CompleteStage_OlderOpenReviewBlocksEvenWithNewerClosedReview(DesignReviewStatus status)
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DESIGN_MANAGER"));
        var userId = UserIdOf(Client);
        var openId = await WithDbAsync(async db =>
        {
            DesignReview Review(int number, DesignReviewStatus state) => new()
            {
                DesignProjectId = fixture.DesignProjectId,
                ConceptRevisionId = fixture.ConceptRevisionId,
                Stage = DesignReviewStage.Concept,
                RevisionNumber = number,
                Status = state,
                DesignManagerUserId = userId,
            };
            var open = Review(1, status);
            db.DesignReviews.AddRange(open, Review(2, DesignReviewStatus.Rejected));
            await db.SaveChangesAsync();
            return open.Id;
        });
        var path = $"/api/design-projects/{fixture.DesignProjectId}/reviews/complete-stage";
        using var rejected = await SendWithKeyAsync(HttpMethod.Post, path, new
        {
            stage = "Concept",
            conceptRevisionId = fixture.ConceptRevisionId,
            decision = "Rejected",
        });
        rejected.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var error = await ReadJsonAsync(rejected);
        error.GetProperty("code").GetString().Should().Be("DESIGN_STAGE_REVIEW_OPEN");
        error.GetProperty("details").GetProperty("reviewId").GetInt32().Should().Be(openId);
    }

    [Fact]
    public async Task CompleteStage_ApprovalWithDifferentCasingStillRequiresFinalizePermission()
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DESIGN_MANAGER"));

        using var result = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews/complete-stage",
            new { Stage = "concept", Decision = "clientapproved", conceptRevisionId = fixture.ConceptRevisionId });

        result.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadJsonAsync(result)).GetProperty("code").GetString().Should().Be("DESIGN_STAGE_FORBIDDEN");
        (await WithDbAsync(db => db.DesignReviews.AnyAsync(item => item.DesignProjectId == fixture.DesignProjectId)))
            .Should().BeFalse();
    }

    [Fact]
    public async Task RecipientCandidates_IdentifyRoleAndDepartmentWithoutWideningEligibility()
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));
        var response = await Client.GetAsync($"/api/design-projects/{fixture.DesignProjectId}/reviews/recipient-candidates");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var candidates = (await ReadJsonAsync(response)).EnumerateArray().ToList();
        candidates.Should().NotBeEmpty();
        foreach (var candidate in candidates)
        {
            candidate.GetProperty("roleName").GetString().Should().NotBeNullOrWhiteSpace();
            candidate.GetProperty("roleCode").GetString().Should().NotBeNullOrWhiteSpace();
            candidate.TryGetProperty("departmentId", out _).Should().BeTrue();
            candidate.TryGetProperty("departmentLabelKey", out _).Should().BeTrue();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CustomRole_ReceivesReviewOnlyWithExplicitCapability(bool granted)
    {
        var fixture = await CreateFixtureAsync();
        var recipient = await WithDbAsync(async db =>
        {
            var original = await UserAsync(db, "SALE");
            var role = new NihomeBackend.Models.Rbac.Role
            {
                Code = $"NIC-CM-{Guid.NewGuid():N}",
                Name = "NICON CM review recipient",
                IsActive = true,
            };
            if (granted)
                role.RolePermissions.Add(new NihomeBackend.Models.Rbac.RolePermission
                {
                    PermissionId = await db.Permissions.Where(item => item.Module == "design.reviews" && item.Action == "receive")
                        .Select(item => item.Id).SingleAsync(),
                });
            var user = new ApplicationUser
            {
                PhoneNumber = $"098{Random.Shared.Next(1000000, 9999999)}",
                FullName = "CM góp ý nhà xưởng NICON",
                Email = $"cm-{Guid.NewGuid():N}@example.test",
                PasswordHash = original.PasswordHash,
                RoleEntity = role,
                Role = UserRole.USER,
                IsActive = true,
            };
            db.Add(user);
            await db.SaveChangesAsync();
            return new { user.Id, user.PhoneNumber };
        });
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));
        using var candidates = await Client.GetAsync($"/api/design-projects/{fixture.DesignProjectId}/reviews/recipient-candidates");
        candidates.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(candidates)).EnumerateArray().Any(item => item.GetProperty("userId").GetInt32() == recipient.Id)
            .Should().Be(granted);
        using var created = await SendWithKeyAsync(HttpMethod.Post, $"/api/design-projects/{fixture.DesignProjectId}/reviews", new
        {
            stage = "Concept",
            title = "NICON custom CM recipient",
            recipientUserIds = new[] { recipient.Id },
            projectDocumentIds = new[] { fixture.DocumentId, fixture.PerspectiveDocumentId },
            conceptRevisionId = fixture.ConceptRevisionId,
        });
        created.StatusCode.Should().Be(granted ? HttpStatusCode.Created : HttpStatusCode.BadRequest,
            await created.Content.ReadAsStringAsync());
        if (!granted)
        {
            (await WithDbAsync(db => db.DesignReviews.CountAsync(item => item.DesignProjectId == fixture.DesignProjectId)))
                .Should().Be(0);
            return;
        }
        var body = await ReadJsonAsync(created);
        var reviewId = body.GetProperty("id").GetInt32();
        using var submitted = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews/{reviewId}/submit-internal",
            new { rowVersion = body.GetProperty("rowVersion").GetString() });
        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
        await AuthTestHelper.AuthenticateAsync(Client,
            client => AuthTestHelper.LoginAsync(client, recipient.PhoneNumber, TestDataSeeder.DefaultPassword));
        (await Client.GetAsync($"/api/design-projects/{fixture.DesignProjectId}/reviews"))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.GetAsync($"/api/design-projects/{fixture.DesignProjectId}"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var comment = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews/{reviewId}/comments", new { body = "CM đã xem hồ sơ NICON." });
        comment.StatusCode.Should().Be(HttpStatusCode.OK, await comment.Content.ReadAsStringAsync());
    }
    public DesignReviewsControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task ConceptDraft_CanCorrectFileAndWaiver_ButFrozenRevisionCannotChange()
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));
        using var revisions = await Client.GetAsync($"/api/concept-options/{fixture.ConceptOptionId}/revisions");
        revisions.StatusCode.Should().Be(HttpStatusCode.OK);
        var artifactId = (await ReadJsonAsync(revisions))[0].GetProperty("artifacts")
            .EnumerateArray().Single(item => item.GetProperty("projectDocumentId").GetInt64() == fixture.DocumentId)
            .GetProperty("id").GetInt32();
        using var removed = await Client.DeleteAsync(
            $"/api/concept-options/{fixture.ConceptOptionId}/revisions/{fixture.ConceptRevisionId}/artifacts/{artifactId}");
        removed.StatusCode.Should().Be(HttpStatusCode.OK, await removed.Content.ReadAsStringAsync());
        (await ReadJsonAsync(removed)).GetProperty("artifacts").GetArrayLength().Should().Be(1);

        using var invalidFloor = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/concept-options/{fixture.ConceptOptionId}/revisions/{fixture.ConceptRevisionId}/artifacts", new
            {
                projectDocumentId = fixture.DocumentId,
                kind = "FloorPlan",
            });
        invalidFloor.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var floor = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/concept-options/{fixture.ConceptOptionId}/revisions/{fixture.ConceptRevisionId}/artifacts", new
            {
                projectDocumentId = fixture.DocumentId,
                kind = "FloorPlan",
                floorLabel = "Tầng trệt",
            });
        floor.StatusCode.Should().Be(HttpStatusCode.BadRequest); // waiver must be removed first
        using var removeWaiver = await Client.DeleteAsync(
            $"/api/concept-options/{fixture.ConceptOptionId}/revisions/{fixture.ConceptRevisionId}/waivers/FloorPlan");
        removeWaiver.StatusCode.Should().Be(HttpStatusCode.OK);
        using var addFloor = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/concept-options/{fixture.ConceptOptionId}/revisions/{fixture.ConceptRevisionId}/artifacts", new
            {
                projectDocumentId = fixture.DocumentId,
                kind = "FloorPlan",
                floorLabel = "Tầng trệt",
            });
        addFloor.StatusCode.Should().Be(HttpStatusCode.OK, await addFloor.Content.ReadAsStringAsync());
        (await ReadJsonAsync(addFloor)).GetProperty("artifacts").EnumerateArray()
            .Should().ContainSingle(item => item.GetProperty("floorLabel").GetString() == "Tầng trệt");

        await WithDbAsync(async db =>
        {
            var revision = await db.ConceptRevisions.SingleAsync(item => item.Id == fixture.ConceptRevisionId);
            revision.FrozenAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        });
        using var afterFreeze = await Client.DeleteAsync(
            $"/api/concept-options/{fixture.ConceptOptionId}/revisions/{fixture.ConceptRevisionId}/waivers/Section");
        afterFreeze.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.ConceptChecklistWaivers.CountAsync(item =>
            item.ConceptRevisionId == fixture.ConceptRevisionId && item.Kind == ConceptArtifactKind.Section)))
            .Should().Be(1);
    }

    [Fact]
    public async Task Lifecycle_EnforcesApprovedTaskAndRecipientScopedCommenting()
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));

        using var create = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews", new
            {
                stage = "Concept",
                title = "Phương án Concept nhà máy NICON R01",
                recipientUserIds = new[] { fixture.RecipientUserId },
                projectDocumentIds = new[] { fixture.DocumentId, fixture.PerspectiveDocumentId },
                conceptRevisionId = fixture.ConceptRevisionId,
            });
        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync());
        var created = await ReadJsonAsync(create);
        var reviewId = created.GetProperty("id").GetInt32();

        using var submit = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews/{reviewId}/submit-internal", new
            {
                rowVersion = created.GetProperty("rowVersion").GetString(),
            });
        submit.StatusCode.Should().Be(HttpStatusCode.OK, await submit.Content.ReadAsStringAsync());
        (await WithDbAsync(db => db.Notifications.Where(item => item.UserId == fixture.RecipientUserId &&
            item.RefEntityType == "DesignReview" && item.RefEntityId == reviewId &&
            item.TemplateCode == "design-review.internal").Select(item => item.LinkUrl).SingleAsync()))
            .Should().Be($"/admin/design-reviews/{fixture.DesignProjectId}?reviewId={reviewId}");

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));
        (await Client.GetAsync($"/api/design-projects/{fixture.DesignProjectId}"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var list = await Client.GetAsync($"/api/design-projects/{fixture.DesignProjectId}/reviews");
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        var recipientReview = (await ReadJsonAsync(list)).EnumerateArray().Single();
        recipientReview.GetProperty("canManage").GetBoolean().Should().BeFalse();
        recipientReview.GetProperty("canComment").GetBoolean().Should().BeTrue();

        using var comment = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews/{reviewId}/comments", new
            {
                body = "Kinh doanh đề nghị xác nhận vật liệu hoàn thiện theo brief khách hàng.",
                projectDocumentId = fixture.DocumentId,
            });
        comment.StatusCode.Should().Be(HttpStatusCode.OK, await comment.Content.ReadAsStringAsync());
        var commented = await ReadJsonAsync(comment);
        commented.GetProperty("comments")[0].GetProperty("projectDocumentId").GetInt64()
            .Should().Be(fixture.DocumentId);

        using var invalidDocument = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews/{reviewId}/comments", new
            {
                body = "Không được gắn sang tài liệu ngoài đợt trình.",
                projectDocumentId = fixture.AcceptanceDocumentId,
            });
        invalidDocument.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.DesignReviewComments.CountAsync(item =>
            item.DesignReviewId == reviewId))).Should().Be(1);

        using var generalComment = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews/{reviewId}/comments", new
            {
                body = "Lưu ý chung cho bộ hồ sơ.",
            });
        generalComment.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(generalComment)).GetProperty("comments")[1]
            .GetProperty("projectDocumentId").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        using var unrelated = await Client.GetAsync($"/api/design-projects/{fixture.DesignProjectId}/reviews");
        unrelated.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(unrelated)).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task TeamMemberWithEditRight_CreatesAndSendsTheDossier_ButAnEngineerOutsideTheTeamCannot()
    {
        var fixture = await CreateFixtureAsync();
        await WithDbAsync(async db =>
        {
            var project = await db.DesignProjects.SingleAsync(item => item.Id == fixture.DesignProjectId);
            var architect = await UserAsync(db, "ARCHITECT");
            var member = Member(project.OperationalProjectId!.Value, architect.Id, project.ProjectManagerUserId!.Value, "Kiến trúc sư");
            member.Roles.Add(new OperationalProjectMemberRole
            {
                RoleCode = ProjectTeamRoleCode.Architect,
                Scope = ProjectRoleScope.Project,
                StartedAt = member.StartedAt,
            });
            db.OperationalProjectMembers.Add(member);
            await db.SaveChangesAsync();
        });
        var body = new
        {
            stage = "Concept",
            title = "Phương án Concept do kiến trúc sư lập",
            recipientUserIds = new[] { fixture.RecipientUserId },
            projectDocumentIds = new[] { fixture.DocumentId, fixture.PerspectiveDocumentId },
            conceptRevisionId = fixture.ConceptRevisionId,
        };

        // A design engineer who is not on this dossier's team may not write in it.
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "MEP_ENGINEER"));
        using var refused = await SendWithKeyAsync(HttpMethod.Post, $"/api/design-projects/{fixture.DesignProjectId}/reviews", body);
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ARCHITECT"));
        using var create = await SendWithKeyAsync(HttpMethod.Post, $"/api/design-projects/{fixture.DesignProjectId}/reviews", body);
        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync());
        var created = await ReadJsonAsync(create);
        using var submit = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews/{created.GetProperty("id").GetInt32()}/submit-internal",
            new { rowVersion = created.GetProperty("rowVersion").GetString() });
        submit.StatusCode.Should().Be(HttpStatusCode.OK, await submit.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Create_WithDepartmentOnlyRecipients_ExpandsToDepartmentMembers()
    {
        var fixture = await CreateFixtureAsync();
        var departmentId = await WithDbAsync(db => db.Users
            .Where(user => user.Id == fixture.RecipientUserId)
            .Select(user => user.RoleEntity!.RoleGroupId)
            .SingleAsync());
        departmentId.Should().NotBeNull("business roles are grouped by department");
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));

        using var create = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews", new
            {
                stage = "Concept",
                title = "Phương án Concept gửi theo phòng ban",
                recipientDepartmentRoleGroupIds = new[] { departmentId!.Value },
                projectDocumentIds = new[] { fixture.DocumentId, fixture.PerspectiveDocumentId },
                conceptRevisionId = fixture.ConceptRevisionId,
            });

        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync());
        var recipients = (await ReadJsonAsync(create)).GetProperty("recipients").EnumerateArray()
            .Select(item => item.GetProperty("userId").GetInt32())
            .ToList();
        recipients.Should().Contain(fixture.RecipientUserId);
    }

    [Fact]
    public async Task SubmitInternal_WhenEvidenceHashChanged_ReturnsBadRequestAndKeepsDraft()
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));
        using var create = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews", new
            {
                stage = "Concept",
                title = "Concept R01 kiểm tra tính bất biến",
                recipientUserIds = new[] { fixture.RecipientUserId },
                projectDocumentIds = new[] { fixture.DocumentId, fixture.PerspectiveDocumentId },
                conceptRevisionId = fixture.ConceptRevisionId,
            });
        create.EnsureSuccessStatusCode();
        var created = await ReadJsonAsync(create);
        var reviewId = created.GetProperty("id").GetInt32();
        await WithDbAsync(async db =>
        {
            var document = await db.ProjectDocuments.SingleAsync(item => item.Id == fixture.DocumentId);
            document.Sha256 = new string('f', 64);
            await db.SaveChangesAsync();
        });

        using var submit = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews/{reviewId}/submit-internal", new
            {
                rowVersion = created.GetProperty("rowVersion").GetString(),
            });

        submit.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.DesignReviews.Where(item => item.Id == reviewId)
            .Select(item => item.Status).SingleAsync())).Should().Be(DesignReviewStatus.Draft);
    }

    [Fact]
    public async Task ConceptDecision_RequiresSignedAcceptanceAndPreservesRejectedState()
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));
        using var create = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews", new
            {
                stage = "Concept",
                title = "Phương án kiến trúc NICON trình chủ đầu tư",
                recipientUserIds = new[] { fixture.RecipientUserId },
                projectDocumentIds = new[] { fixture.DocumentId, fixture.PerspectiveDocumentId },
                conceptRevisionId = fixture.ConceptRevisionId,
            });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var review = await ReadJsonAsync(create);
        var reviewId = review.GetProperty("id").GetInt32();
        foreach (var action in new[] { "submit-internal", "consolidate", "submit-client" })
        {
            object body = action == "consolidate"
                ? new { internalSummary = "Đã tổng hợp góp ý Kinh doanh.", rowVersion = review.GetProperty("rowVersion").GetString() }
                : new { rowVersion = review.GetProperty("rowVersion").GetString() };
            using var response = await SendWithKeyAsync(HttpMethod.Post,
                $"/api/design-projects/{fixture.DesignProjectId}/reviews/{reviewId}/{action}", body);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            review = await ReadJsonAsync(response);
        }

        using var missing = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews/{reviewId}/client-decision", new
            {
                decision = "ClientApproved",
                rowVersion = review.GetProperty("rowVersion").GetString(),
            });
        missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.DesignReviews.Where(item => item.Id == reviewId)
            .Select(item => item.Status).SingleAsync())).Should().Be(DesignReviewStatus.SubmittedToClient);

        using var missingSource = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/concept-options/{fixture.ConceptOptionId}/revisions/{fixture.ConceptRevisionId}/feedback", new
            {
                customerName = "Ông Trần Minh",
                channel = "Họp",
                occurredAt = DateTime.UtcNow,
                comment = "Cần làm rõ lối tiếp cận sảnh chính.",
            });
        missingSource.StatusCode.Should().Be(HttpStatusCode.Gone);
        (await WithDbAsync(db => db.ConceptFeedback.CountAsync(item =>
            item.ConceptRevisionId == fixture.ConceptRevisionId))).Should().Be(0);

        var feedbackId = await WithDbAsync(async db =>
        {
            var feedback = new ConceptFeedback
            {
                ConceptRevisionId = fixture.ConceptRevisionId,
                CustomerName = "Ông Trần Minh",
                Channel = "Họp trực tiếp với chủ đầu tư",
                EvidenceSource = "Biên bản họp Concept ngày 21/10, mục 3",
                OccurredAt = DateTime.UtcNow,
                Comment = "Cần làm rõ lối tiếp cận sảnh chính.",
                ProjectDocumentId = fixture.PerspectiveDocumentId,
                CreatedByUserId = UserIdOf(Client),
            };
            db.ConceptFeedback.Add(feedback);
            await db.SaveChangesAsync();
            return feedback.Id;
        });
        var revisionPath = $"/api/concept-options/{fixture.ConceptOptionId}/revisions";
        using var visibleHistory = await Client.GetAsync(revisionPath);
        (await ReadJsonAsync(visibleHistory))[0].GetProperty("feedback")[0].GetProperty("id").GetInt32().Should().Be(feedbackId);
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));
        using var hiddenHistory = await Client.GetAsync(revisionPath);
        hiddenHistory.IsSuccessStatusCode.Should().BeFalse();
        using var forbiddenReply = await SendWithKeyAsync(HttpMethod.Post,
            $"{revisionPath}/{fixture.ConceptRevisionId}/feedback/{feedbackId}/response",
            new { response = "Unauthorized", outcome = "Unauthorized" });
        forbiddenReply.IsSuccessStatusCode.Should().BeFalse();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));
        var stagePath = $"/api/design-projects/{fixture.DesignProjectId}/reviews/complete-stage?stage=Concept";
        using var reviewPreview = await Client.GetAsync(stagePath);
        (await ReadJsonAsync(reviewPreview)).GetProperty("missingItems").EnumerateArray().Should()
            .Contain(item => item.GetProperty("code").GetString() == "DESIGN_STAGE_FEEDBACK_OPEN");
        using var missingOutcome = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/concept-options/{fixture.ConceptOptionId}/revisions/{fixture.ConceptRevisionId}/feedback/{feedbackId}/response", new
            {
                response = "Đã bổ sung lối tiếp cận.",
            });
        missingOutcome.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.ConceptFeedback.Where(item => item.Id == feedbackId)
            .Select(item => item.Response).SingleAsync())).Should().BeNull();
        using var responseToCustomer = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/concept-options/{fixture.ConceptOptionId}/revisions/{fixture.ConceptRevisionId}/feedback/{feedbackId}/response", new
            {
                response = "Đã bổ sung lối tiếp cận và gửi bản phối cảnh cập nhật để xác nhận.",
                outcome = "Chủ đầu tư xác nhận lối tiếp cận phù hợp.",
            });
        responseToCustomer.StatusCode.Should().Be(HttpStatusCode.OK);
        var recordedFeedback = (await ReadJsonAsync(responseToCustomer)).GetProperty("feedback")[0];
        recordedFeedback.GetProperty("evidenceSource").GetString().Should().Be("Biên bản họp Concept ngày 21/10, mục 3");
        recordedFeedback.GetProperty("outcome").GetString().Should().Be("Chủ đầu tư xác nhận lối tiếp cận phù hợp.");
        recordedFeedback.GetProperty("occurredAt").GetString().Should().EndWith("Z");
        recordedFeedback.GetProperty("respondedAt").GetString().Should().EndWith("Z");
        using var duplicateResponse = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/concept-options/{fixture.ConceptOptionId}/revisions/{fixture.ConceptRevisionId}/feedback/{feedbackId}/response", new
            {
                response = "Không được ghi đè lịch sử phản hồi.",
                outcome = "Không thay đổi.",
            });
        duplicateResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var decisionPath = $"/api/design-projects/{fixture.DesignProjectId}/reviews/{reviewId}/client-decision";
        var approvalRequest = new
        {
            decision = "ClientApproved",
            clientAcceptanceDocumentId = fixture.AcceptanceDocumentId,
            clientAcceptanceSignedBy = "Ông Trần Minh, đại diện chủ đầu tư",
            clientAcceptanceSignedOn = "2026-10-21",
            rowVersion = review.GetProperty("rowVersion").GetString(),
        };
        using var noKey = await Client.PostAsJsonAsync(decisionPath, approvalRequest);
        noKey.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(noKey)).GetProperty("code").GetString().Should().Be("IDEMPOTENCY_KEY_INVALID");
        var key = Guid.NewGuid().ToString("N");
        using var approved = await SendWithKeyAsync(HttpMethod.Post, decisionPath, approvalRequest, key);
        approved.StatusCode.Should().Be(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync());
        var approval = await ReadJsonAsync(approved);
        approval.GetProperty("clientAcceptanceDocumentId").GetInt64().Should().Be(fixture.AcceptanceDocumentId);
        approval.GetProperty("clientAcceptanceSignedAt").GetDateTime().Should()
            .Be(new DateTime(2026, 10, 20, 17, 0, 0, DateTimeKind.Utc));

        Task<int> NotificationCount() => WithDbAsync(db => db.Notifications.CountAsync(item =>
            item.TemplateCode == "design-review.client-decision" && item.RefEntityId == reviewId &&
            item.UserId == fixture.RecipientUserId));
        (await NotificationCount()).Should().Be(1);
        using var replay = await SendWithKeyAsync(HttpMethod.Post, decisionPath, approvalRequest, key);
        replay.StatusCode.Should().Be(HttpStatusCode.OK);
        replay.Headers.GetValues("Idempotency-Replayed").Should().ContainSingle().Which.Should().Be("true");
        (await ReadJsonAsync(replay)).GetProperty("id").GetInt32().Should().Be(reviewId);
        (await NotificationCount()).Should().Be(1);
        using var wrongPayload = await SendWithKeyAsync(HttpMethod.Post, decisionPath, new { decision = "Rejected" }, key);
        wrongPayload.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJsonAsync(wrongPayload)).GetProperty("code").GetString().Should().Be("IDEMPOTENCY_PAYLOAD_MISMATCH");
    }

    [Fact]
    public async Task ConceptReview_RejectsUnselectedRevisionAndKeepsState()
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));
        using var create = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews", new
            {
                stage = "Concept",
                title = "Không xác định phương án được duyệt",
                recipientUserIds = new[] { fixture.RecipientUserId },
                projectDocumentIds = new[] { fixture.DocumentId, fixture.PerspectiveDocumentId },
            });
        create.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.DesignReviews.CountAsync(item =>
            item.DesignProjectId == fixture.DesignProjectId))).Should().Be(0);
    }

    [Theory]
    [InlineData(false, false, "ClientChangesRequested")]
    [InlineData(true, false, "ClientChangesRequested")]
    [InlineData(false, true, "ClientChangesRequested")]
    [InlineData(true, true, "Rejected")]
    public async Task NegativeClientDecision_CreateR01_PreservesR00AndRejectsIncompleteSubmission(
        bool newerDraft, bool legacyShared, string clientDecision)
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));
        using var create = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews", new
            {
                stage = "Concept",
                title = "Phương án sân trong trình khách",
                recipientUserIds = new[] { fixture.RecipientUserId },
                projectDocumentIds = new[] { fixture.DocumentId, fixture.PerspectiveDocumentId },
                conceptRevisionId = fixture.ConceptRevisionId,
            });
        create.EnsureSuccessStatusCode();
        var review = await ReadJsonAsync(create);
        var reviewId = review.GetProperty("id").GetInt32();
        if (newerDraft)
        {
            using var extraDraft = await SendWithKeyAsync(HttpMethod.Post,
                $"/api/design-projects/{fixture.DesignProjectId}/reviews", new
                {
                    stage = "Concept",
                    title = "Nháp tham khảo chưa trình",
                    recipientUserIds = new[] { fixture.RecipientUserId },
                    projectDocumentIds = new[] { fixture.DocumentId, fixture.PerspectiveDocumentId },
                    conceptRevisionId = fixture.ConceptRevisionId,
                });
            extraDraft.EnsureSuccessStatusCode();
        }
        foreach (var action in new[] { "submit-internal", "consolidate", "submit-client" })
        {
            using var step = await SendWithKeyAsync(HttpMethod.Post,
                $"/api/design-projects/{fixture.DesignProjectId}/reviews/{reviewId}/{action}", new
                {
                    internalSummary = "Kinh doanh tổng hợp để trình chủ đầu tư.",
                    rowVersion = review.GetProperty("rowVersion").GetString(),
                });
            step.EnsureSuccessStatusCode();
            review = await ReadJsonAsync(step);
        }
        using var decision = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews/{reviewId}/client-decision", new
            {
                decision = clientDecision,
                clientDecisionSpeaker = "Trần Minh",
                clientDecisionChannel = "Họp",
                clientDecisionStatedOn = "2026-10-21",
                clientDecisionEvidenceSource = "Biên bản họp",
                note = "Chủ đầu tư yêu cầu điều chỉnh sảnh.",
                rowVersion = review.GetProperty("rowVersion").GetString(),
            });
        decision.EnsureSuccessStatusCode();
        var storedDecision = await ReadJsonAsync(decision);
        storedDecision.GetProperty("status").GetString().Should().Be(clientDecision);
        storedDecision.GetProperty("clientDecisionSpeaker").GetString().Should().Be("Trần Minh");
        storedDecision.GetProperty("clientDecisionChannel").GetString().Should().Be("Họp");
        storedDecision.GetProperty("clientDecisionStatedOn").GetString().Should().Be("2026-10-21");
        storedDecision.GetProperty("clientDecisionEvidenceSource").GetString().Should().Be("Biên bản họp");
        if (legacyShared)
        {
            await WithDbAsync(async db =>
            {
                var legacy = await db.DesignReviews.Include(item => item.Documents).SingleAsync(item => item.Id == reviewId);
                legacy.ConceptRevisionId = null;
                var other = new ConceptOption { DesignProjectId = fixture.DesignProjectId, Name = "Phương án mặt đứng phụ trong hồ sơ cũ" };
                db.ConceptOptions.Add(other);
                await db.SaveChangesAsync();
                // A historical shared submission links more than one option.
                legacy.Documents.Single(item => item.ProjectDocumentId == fixture.PerspectiveDocumentId)
                    .SourceRecordIdSnapshot = other.Id;
                await db.SaveChangesAsync();
            });
        }
        using var before = await Client.GetAsync($"/api/concept-options/{fixture.ConceptOptionId}/revisions");
        (await ReadJsonAsync(before))[0].GetProperty("canCreateRevision").GetBoolean().Should().BeTrue();
        using var withoutReason = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/concept-options/{fixture.ConceptOptionId}/revisions", new { reasonCode = "not-a-reason" });
        withoutReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var next = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/concept-options/{fixture.ConceptOptionId}/revisions", new { reasonCode = "client-request" });
        next.StatusCode.Should().Be(HttpStatusCode.OK, await next.Content.ReadAsStringAsync());
        var nextRevision = await ReadJsonAsync(next);
        nextRevision.GetProperty("number").GetInt32().Should().Be(1);
        nextRevision.GetProperty("artifacts").GetArrayLength().Should().Be(0);
        nextRevision.GetProperty("reasonCode").GetString().Should().Be("client-request");
        using var duplicate = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/concept-options/{fixture.ConceptOptionId}/revisions", new { reasonCode = "client-request" });
        duplicate.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var incomplete = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews", new
            {
                stage = "Concept",
                title = "R01 chưa đủ hồ sơ",
                recipientUserIds = new[] { fixture.RecipientUserId },
                projectDocumentIds = new[] { fixture.DocumentId, fixture.PerspectiveDocumentId },
                conceptRevisionId = nextRevision.GetProperty("id").GetInt32(),
            });
        incomplete.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var history = await Client.GetAsync($"/api/concept-options/{fixture.ConceptOptionId}/revisions");
        var revisions = await ReadJsonAsync(history);
        revisions.GetArrayLength().Should().Be(2);
        var original = revisions.EnumerateArray().Single(item => item.GetProperty("id").GetInt32() == fixture.ConceptRevisionId);
        original.GetProperty("frozenAt").ValueKind.Should().Be(System.Text.Json.JsonValueKind.String);
        original.GetProperty("artifacts").GetArrayLength().Should().Be(2);
        (await WithDbAsync(db => db.DesignReviews.CountAsync(item => item.DesignProjectId == fixture.DesignProjectId)))
            .Should().Be(newerDraft ? 2 : 1);
    }

    [Theory]
    [InlineData(DesignTaskApprovalStatus.Pending)]
    [InlineData(DesignTaskApprovalStatus.Approved)]
    public async Task UpdateTask_SubmittedScopeIsImmutable(DesignTaskApprovalStatus approvalStatus)
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));

        await WithDbAsync(async db =>
        {
            var task = await db.DesignScheduleTasks.SingleAsync(item => item.DesignProjectId == fixture.DesignProjectId);
            task.ApprovalStatus = approvalStatus;
            await db.SaveChangesAsync();
        });
        var original = await WithDbAsync(db => db.DesignScheduleTasks.AsNoTracking()
            .SingleAsync(task => task.DesignProjectId == fixture.DesignProjectId));
        original.Status.Should().Be(DesignScheduleStatus.Completed);
        original.ApprovalStatus.Should().Be(approvalStatus);
        var originalHistoryCount = await WithDbAsync(db => db.DesignScheduleHistory.CountAsync(item =>
            item.OperationalProjectId == original.OperationalProjectId));
        var replacementScope = "Revised scope: coordinate structural design for an additional production floor";

        using var updatedResponse = await SendWithKeyAsync(HttpMethod.Put,
            $"/api/operational-projects/{original.OperationalProjectId}/design-schedule/tasks/{original.Id}", new
            {
                code = original.Code,
                name = replacementScope,
                description = "Scope changed after Design Lead approval; the previous approval cannot cover this work.",
                departmentCode = "design",
                assigneeMemberId = original.AssigneeMemberId,
                approverMemberId = original.ApproverMemberId,
                parentTaskId = original.ParentTaskId,
                resourceSummary = original.ResourceSummary,
                vendorId = original.VendorId,
                downstreamContractId = original.DownstreamContractId,
                isCritical = original.IsCritical,
                isMilestone = original.IsMilestone,
                plannedStart = original.PlannedStart,
                plannedEnd = original.PlannedEnd,
                actualStart = original.PlannedStart,
                actualEnd = original.PlannedEnd,
                status = "Completed",
                progressPercent = 100,
                weight = original.Weight,
                predecessorTaskIds = Array.Empty<int>(),
                ccMemberIds = Array.Empty<int>(),
                rowVersion = Convert.ToBase64String(original.RowVersion),
            });
        updatedResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest,
            await updatedResponse.Content.ReadAsStringAsync());

        var persisted = await WithDbAsync(db => db.DesignScheduleTasks.AsNoTracking()
            .SingleAsync(task => task.Id == original.Id));
        persisted.Name.Should().Be(original.Name);
        persisted.ApprovalStatus.Should().Be(approvalStatus);
        persisted.RowVersion.Should().Equal(original.RowVersion);
        (await WithDbAsync(db => db.DesignScheduleHistory.CountAsync(item =>
            item.OperationalProjectId == original.OperationalProjectId))).Should().Be(originalHistoryCount);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task TaskApproval_EndedAssignmentCannotSubmitOrReview(bool reviewing, bool endApprover)
    {
        var fixture = await CreateFixtureAsync();
        var task = await WithDbAsync(async db =>
        {
            var item = await db.DesignScheduleTasks.Include(x => x.AssigneeMember)
                .Include(x => x.ApproverMember).SingleAsync(x => x.DesignProjectId == fixture.DesignProjectId);
            item.Status = reviewing ? DesignScheduleStatus.Completed : DesignScheduleStatus.InProgress;
            item.ApprovalStatus = reviewing ? DesignTaskApprovalStatus.Pending : DesignTaskApprovalStatus.NotSubmitted;
            item.ProgressPercent = reviewing ? 100 : 90;
            if (endApprover) item.ApproverMember.EndedAt = DateTime.UtcNow.AddMinutes(-1);
            else item.AssigneeMember.EndedAt = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
            return item;
        });
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client,
            reviewing ? "DEPT_HEAD:DESIGN" : "DESIGN_MANAGER"));
        var uri = $"/api/operational-projects/{task.OperationalProjectId}/design-schedule/tasks/{task.Id}";
        using var response = await SendWithKeyAsync(HttpMethod.Post, uri + (reviewing ? "/review" : "/complete"),
            new { decision = "Approve", rowVersion = Convert.ToBase64String(task.RowVersion) });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
        var persisted = await WithDbAsync(db => db.DesignScheduleTasks.AsNoTracking().SingleAsync(x => x.Id == task.Id));
        persisted.Status.Should().Be(task.Status);
        persisted.ApprovalStatus.Should().Be(task.ApprovalStatus);
        persisted.RowVersion.Should().Equal(task.RowVersion);
    }

    [Fact]
    public async Task TaskApproval_RevokedDesignLeadCannotReviewWhileProjectMembershipRemains()
    {
        var fixture = await CreateFixtureAsync();
        var task = await WithDbAsync(async db =>
        {
            var item = await db.DesignScheduleTasks.Include(x => x.ApproverMember).ThenInclude(x => x.Roles)
                .SingleAsync(x => x.DesignProjectId == fixture.DesignProjectId);
            item.ApprovalStatus = DesignTaskApprovalStatus.Pending;
            foreach (var role in item.ApproverMember.Roles) role.EndedAt = DateTime.UtcNow.AddMinutes(-1);
            (await db.DesignProjects.SingleAsync(x => x.Id == fixture.DesignProjectId)).DesignLeadUserId = null;
            await db.SaveChangesAsync();
            return item;
        });
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:DESIGN"));
        using var response = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{task.OperationalProjectId}/design-schedule/tasks/{task.Id}/review",
            new { decision = "Approve", rowVersion = Convert.ToBase64String(task.RowVersion) });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
        (await WithDbAsync(db => db.DesignScheduleTasks.AsNoTracking().SingleAsync(x => x.Id == task.Id)))
            .ApprovalStatus.Should().Be(DesignTaskApprovalStatus.Pending);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DesignManagerUpload_RequiresCurrentProjectAssignment(bool assigned)
    {
        var fixture = await CreateFixtureAsync();
        var project = await WithDbAsync(db => db.DesignProjects.AsNoTracking()
            .SingleAsync(item => item.Id == fixture.DesignProjectId));
        var manager = await WithDbAsync(db => db.Users.AsNoTracking()
            .Where(item => item.Id == project.ProjectManagerUserId)
            .Select(item => new { item.Id, item.IsActive, RoleCode = item.RoleEntity!.Code })
            .SingleAsync());
        manager.IsActive.Should().BeTrue();
        manager.RoleCode.Should().Be("DESIGN_MANAGER");
        (await WithDbAsync(db => db.OperationalProjectMembers.AnyAsync(member =>
            member.OperationalProjectId == project.OperationalProjectId &&
            member.UserId == manager.Id && member.EndedAt == null))).Should().BeTrue();
        var originalCount = await WithDbAsync(db => db.ProjectDocuments.CountAsync(item =>
            item.OperationalProjectId == project.OperationalProjectId));
        if (!assigned)
        {
            await WithDbAsync(async db =>
            {
                (await db.DesignProjects.SingleAsync(item => item.Id == project.Id)).ProjectManagerUserId = null;
                (await db.OperationalProjects.SingleAsync(item => item.Id == project.OperationalProjectId)).ProjectManagerUserId = null;
                foreach (var member in await db.OperationalProjectMembers.Where(item =>
                    item.OperationalProjectId == project.OperationalProjectId && item.UserId == manager.Id).ToListAsync())
                    member.EndedAt = DateTime.UtcNow.AddMinutes(-1);
                await db.SaveChangesAsync();
            });
        }

        await AuthTestHelper.AuthenticateAsync(Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));

        using var content = new MultipartFormDataContent();
        var pdfBytes = System.Text.Encoding.ASCII.GetBytes(
            "%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\n%%EOF\n");
        var file = new ByteArrayContent(pdfBytes);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        content.Add(file, "file", "NICON-Concept-Architecture-Review.pdf");
        content.Add(new StringContent("DesignConcept"), "category");
        content.Add(new StringContent("Design"), "sourceModule");
        content.Add(new StringContent("ConceptOption"), "sourceEntityType");
        content.Add(new StringContent(fixture.ConceptOptionId.ToString(
            System.Globalization.CultureInfo.InvariantCulture)), "sourceRecordId");

        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"/api/operational-projects/{project.OperationalProjectId}/documents")
        {
            Content = content,
        };
        request.Headers.Add("Idempotency-Key", $"design-upload-audit-{Guid.NewGuid():N}");
        using var response = await Client.SendAsync(request);

        if (!assigned)
        {
            response.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
            (await WithDbAsync(db => db.ProjectDocuments.CountAsync(item =>
                item.OperationalProjectId == project.OperationalProjectId))).Should().Be(originalCount);
            return;
        }

        response.StatusCode.Should().Be(HttpStatusCode.Created,
            "the active assigned Design Manager with design.projects.manage must reach the design upload fallback; " +
            await response.Content.ReadAsStringAsync());
        var uploaded = await ReadJsonAsync(response);
        uploaded.GetProperty("sourceModule").GetString().Should().Be("Design");
        uploaded.GetProperty("sourceEntityType").GetString().Should().Be("ConceptOption");
        uploaded.GetProperty("sourceRecordId").GetInt64().Should().Be(fixture.ConceptOptionId);
        uploaded.GetProperty("category").GetString().Should().Be("DesignConcept");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InternalReturn_SendsTheDossierBack_AndTheFixIsANewRevision(bool afterConsolidation)
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));
        var (reviewId, review) = await SubmitConceptInternallyAsync(fixture);
        var root = $"/api/design-projects/{fixture.DesignProjectId}/reviews/{reviewId}";
        if (afterConsolidation)
        {
            using var consolidate = await SendWithKeyAsync(HttpMethod.Post, $"{root}/consolidate", new
            {
                internalSummary = "Kinh doanh chưa đồng ý bố trí sân trong.",
                rowVersion = review.GetProperty("rowVersion").GetString(),
            });
            consolidate.EnsureSuccessStatusCode();
            review = await ReadJsonAsync(consolidate);
        }
        var rowVersion = review.GetProperty("rowVersion").GetString();

        using var noReason = await SendWithKeyAsync(HttpMethod.Post, $"{root}/return-internal",
            new { reason = "   ", rowVersion });
        noReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));
        using var byRecipient = await SendWithKeyAsync(HttpMethod.Post, $"{root}/return-internal",
            new { reason = "Người nhận không được trả lại.", rowVersion });
        byRecipient.IsSuccessStatusCode.Should().BeFalse();

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));
        using var returned = await SendWithKeyAsync(HttpMethod.Post, $"{root}/return-internal",
            new { reason = "Sai chỉ giới xây dựng.", rowVersion });
        returned.StatusCode.Should().Be(HttpStatusCode.OK, await returned.Content.ReadAsStringAsync());
        var body = await ReadJsonAsync(returned);
        body.GetProperty("status").GetString().Should().Be("ReturnedInternally");
        body.GetProperty("internalReturnReason").GetString().Should().Be("Sai chỉ giới xây dựng.");
        (await WithDbAsync(db => db.Notifications.CountAsync(item => item.UserId == fixture.RecipientUserId &&
            item.RefEntityId == reviewId && item.TemplateCode == "design-review.internal-returned"))).Should().Be(1);
        (await WithDbAsync(db => db.ConceptOptions.Where(item => item.Id == fixture.ConceptOptionId)
            .Select(item => item.Status).SingleAsync())).Should().Be(ConceptOptionStatus.Drafting);

        // The returned version cannot go to the client; only a new version can carry the fix.
        using var toClient = await SendWithKeyAsync(HttpMethod.Post, $"{root}/submit-client",
            new { rowVersion = body.GetProperty("rowVersion").GetString() });
        toClient.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var before = await Client.GetAsync($"/api/concept-options/{fixture.ConceptOptionId}/revisions");
        var frozen = (await ReadJsonAsync(before))[0];
        frozen.GetProperty("canCreateRevision").GetBoolean().Should().BeTrue();
        frozen.GetProperty("frozenAt").ValueKind.Should().Be(System.Text.Json.JsonValueKind.String);
        using var next = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/concept-options/{fixture.ConceptOptionId}/revisions", new { reasonCode = "internal-error" });
        next.StatusCode.Should().Be(HttpStatusCode.OK, await next.Content.ReadAsStringAsync());
        (await ReadJsonAsync(next)).GetProperty("reasonCode").GetString().Should().Be("internal-error");
    }

    [Fact]
    public async Task InternalReturn_IsRefusedOnceTheClientHasTheDossier()
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));
        var (reviewId, review) = await SubmitConceptInternallyAsync(fixture);
        var root = $"/api/design-projects/{fixture.DesignProjectId}/reviews/{reviewId}";
        foreach (var action in new[] { "consolidate", "submit-client" })
        {
            using var step = await SendWithKeyAsync(HttpMethod.Post, $"{root}/{action}", new
            {
                internalSummary = "Đủ điều kiện trình chủ đầu tư.",
                rowVersion = review.GetProperty("rowVersion").GetString(),
            });
            step.EnsureSuccessStatusCode();
            review = await ReadJsonAsync(step);
        }

        using var returned = await SendWithKeyAsync(HttpMethod.Post, $"{root}/return-internal",
            new { reason = "Muộn rồi.", rowVersion = review.GetProperty("rowVersion").GetString() });

        returned.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.DesignReviews.Where(item => item.Id == reviewId)
            .Select(item => item.Status).SingleAsync())).Should().Be(DesignReviewStatus.SubmittedToClient);
    }

    [Fact]
    public async Task DraftReadiness_ReportsEveryBlockerTheSubmissionWouldHit()
    {
        var fixture = await CreateFixtureAsync();
        await WithDbAsync(async db =>
        {
            db.ConceptChecklistWaivers.Remove(await db.ConceptChecklistWaivers.SingleAsync(item =>
                item.ConceptRevisionId == fixture.ConceptRevisionId && item.Kind == ConceptArtifactKind.Section));
            (await db.ProjectDocuments.SingleAsync(item => item.Id == fixture.DocumentId)).SyncStatus =
                ProjectDocumentSyncStatus.Pending;
            (await db.ProjectDocuments.SingleAsync(item => item.Id == fixture.PerspectiveDocumentId)).SyncStatus =
                ProjectDocumentSyncStatus.Failed;
            // A later version with the client's question on R00 still unanswered.
            var original = await db.ConceptRevisions.SingleAsync(item => item.Id == fixture.ConceptRevisionId);
            original.Number = 1;
            var earlier = new ConceptRevision
            {
                ConceptOptionId = fixture.ConceptOptionId,
                Number = 0,
                FrozenAt = DateTime.UtcNow,
                Feedback =
                [
                    new ConceptFeedback
                    {
                        CustomerName = "Chủ đầu tư", Channel = "Họp", Comment = "Mở rộng sảnh.",
                        OccurredAt = DateTime.UtcNow, CreatedByUserId = fixture.RecipientUserId,
                    },
                ],
            };
            db.ConceptRevisions.Add(earlier);
            await db.SaveChangesAsync();
            return 0;
        });
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));

        using var response = await Client.GetAsync($"/api/concept-options/{fixture.ConceptOptionId}/revisions");
        var latest = (await ReadJsonAsync(response))[0];

        var readiness = latest.GetProperty("readiness");
        readiness.GetProperty("missingKinds").EnumerateArray().Select(item => item.GetString())
            .Should().Equal("Section");
        readiness.GetProperty("needsVisual").GetBoolean().Should().BeFalse();
        readiness.GetProperty("filesWaiting").GetInt32().Should().Be(1);
        readiness.GetProperty("filesBlocked").GetInt32().Should().Be(1);
        readiness.GetProperty("hasUnansweredEarlierFeedback").GetBoolean().Should().BeTrue();
        latest.GetProperty("requiredKinds").GetArrayLength().Should().Be(5);
    }

    [Fact]
    public async Task ClosingADossier_NeedsTheHeadOfDesignAndAReason_AndLeavesItReadOnly()
    {
        var fixture = await CreateFixtureAsync();
        var uri = $"/api/design-projects/{fixture.DesignProjectId}";

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));
        using var byDesigner = await Client.PostAsJsonAsync($"{uri}/close", new { reason = "Khách dừng." });
        byDesigner.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await AuthTestHelper.AuthenticateAsync(Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:DESIGN"));
        using var noReason = await Client.PostAsJsonAsync($"{uri}/close", new { reason = "" });
        noReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var closed = await Client.PostAsJsonAsync($"{uri}/close", new { reason = "Khách dừng dự án." });
        closed.StatusCode.Should().Be(HttpStatusCode.OK, await closed.Content.ReadAsStringAsync());
        (await ReadJsonAsync(closed)).GetProperty("closedReason").GetString().Should().Be("Khách dừng dự án.");

        // A closed dossier is read-only but can still be deleted for good, so staff can clean it up.
        // The stale plan token is refused, which shows the request reached the delete plan check.
        using var delete = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, uri)
        {
            Content = JsonContent.Create(new { planToken = new string('a', 64), confirmation = "stale" }),
        });
        delete.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Data stays readable, and every write path is closed, administrators included.
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        using var detail = await Client.GetAsync(uri);
        var permissions = (await ReadJsonAsync(detail)).GetProperty("effectivePermissions");
        permissions.GetProperty("canView").GetBoolean().Should().BeTrue();
        permissions.GetProperty("canUpdate").GetBoolean().Should().BeFalse();
        using var revisions = await Client.GetAsync($"/api/concept-options/{fixture.ConceptOptionId}/revisions");
        var revision = (await ReadJsonAsync(revisions))[0];
        revision.GetProperty("canCreateRevision").GetBoolean().Should().BeFalse();
        revision.GetProperty("artifacts").GetArrayLength().Should().Be(2);
        using var detach = await Client.DeleteAsync(
            $"/api/concept-options/{fixture.ConceptOptionId}/revisions/{fixture.ConceptRevisionId}/waivers/Section");
        detach.IsSuccessStatusCode.Should().BeFalse();
        using var newReview = await SendWithKeyAsync(HttpMethod.Post, $"{uri}/reviews", new
        {
            stage = "Concept",
            title = "Hồ sơ trình sau khi đóng",
            recipientUserIds = new[] { fixture.RecipientUserId },
            projectDocumentIds = new[] { fixture.DocumentId, fixture.PerspectiveDocumentId },
            conceptRevisionId = fixture.ConceptRevisionId,
        });
        newReview.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var newOption = await SendWithKeyAsync(HttpMethod.Post, "/api/concept-options",
            new { designProjectId = fixture.DesignProjectId, name = "Phương án sau khi đóng" });
        newOption.IsSuccessStatusCode.Should().BeFalse();
        (await WithDbAsync(db => db.ConceptOptions.CountAsync(item =>
            item.DesignProjectId == fixture.DesignProjectId))).Should().Be(1);
    }

    [Fact]
    public async Task ClosingADossier_ClearsItsPendingReviewFromTheRecipientsInbox()
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));
        await SubmitConceptInternallyAsync(fixture);
        async Task<int> PendingReviewsAsync()
        {
            await AuthTestHelper.AuthenticateAsync(Client,
                client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));
            using var response = await Client.GetAsync(
                $"/api/design-approval-inbox/reviews?designProjectId={fixture.DesignProjectId}");
            response.EnsureSuccessStatusCode();
            return (await ReadJsonAsync(response)).GetProperty("total").GetInt32();
        }
        (await PendingReviewsAsync()).Should().Be(1);

        await AuthTestHelper.AuthenticateAsync(Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:DESIGN"));
        using var closed = await Client.PostAsJsonAsync(
            $"/api/design-projects/{fixture.DesignProjectId}/close", new { reason = "Khách dừng dự án." });
        closed.EnsureSuccessStatusCode();

        (await PendingReviewsAsync()).Should().Be(0);
    }

    [Fact]
    public async Task ClosedDossier_RejectsTeamAndDocumentWrites_EvenFromProjectManagersAndAdmins()
    {
        var fixture = await CreateFixtureAsync();
        var (operationalProjectId, newcomerId) = await WithDbAsync(async db => (
            (await db.DesignProjects.SingleAsync(item => item.Id == fixture.DesignProjectId)).OperationalProjectId!.Value,
            (await UserAsync(db, "ARCHITECT")).Id));
        await AuthTestHelper.AuthenticateAsync(Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:DESIGN"));
        using var closed = await Client.PostAsJsonAsync(
            $"/api/design-projects/{fixture.DesignProjectId}/close", new { reason = "Khách dừng dự án." });
        closed.EnsureSuccessStatusCode();
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var team = $"/api/operational-projects/{operationalProjectId}/team";

        using var read = await Client.GetAsync($"{team}?designProjectId={fixture.DesignProjectId}");
        read.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(read)).GetProperty("canManage").GetBoolean().Should().BeFalse();
        var membersBefore = await WithDbAsync(db => db.OperationalProjectMembers.CountAsync(item =>
            item.DesignProjectId == fixture.DesignProjectId));

        using var addMember = await SendWithKeyAsync(HttpMethod.Post, $"{team}/members", new
        {
            userId = newcomerId,
            designProjectId = fixture.DesignProjectId,
            position = "Kiến trúc sư bổ sung",
            startedAt = DateTime.UtcNow.AddDays(-1),
            roles = new[] { new { roleCode = "Architect", scope = "Project" } },
        });
        addMember.IsSuccessStatusCode.Should().BeFalse();
        (await WithDbAsync(db => db.OperationalProjectMembers.CountAsync(item =>
            item.DesignProjectId == fixture.DesignProjectId))).Should().Be(membersBefore);

        using var comment = await Client.PostAsJsonAsync(
            $"{team}/assignments/2147483647/comments?designProjectId={fixture.DesignProjectId}",
            new { body = "Ghi chú sau khi đóng." });
        comment.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(comment)).GetProperty("message").GetString().Should().Contain("đã đóng");

        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent("%PDF-1.4 sau khi đóng"u8.ToArray())
                { Headers = { ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf") } },
              "file", "sau-khi-dong.pdf" },
            { new StringContent("DesignConcept"), "category" },
            { new StringContent("Design"), "sourceModule" },
            { new StringContent(nameof(ConceptOption)), "sourceEntityType" },
            { new StringContent(fixture.ConceptOptionId.ToString()), "sourceRecordId" },
        };
        using var upload = new HttpRequestMessage(HttpMethod.Post,
            $"/api/operational-projects/{operationalProjectId}/documents")
        { Content = form };
        upload.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        var documentsBefore = await WithDbAsync(db => db.ProjectDocuments.CountAsync(item =>
            item.OperationalProjectId == operationalProjectId));
        using var uploaded = await Client.SendAsync(upload);
        uploaded.IsSuccessStatusCode.Should().BeFalse();
        (await WithDbAsync(db => db.ProjectDocuments.CountAsync(item =>
            item.OperationalProjectId == operationalProjectId))).Should().Be(documentsBefore);

        using var removeEvidence = await Client.DeleteAsync(
            $"/api/operational-projects/{operationalProjectId}/documents/{fixture.AcceptanceDocumentId}");
        removeEvidence.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(removeEvidence)).GetProperty("message").GetString().Should().Contain("đã đóng");
    }

    private async Task<(int ReviewId, System.Text.Json.JsonElement Review)> SubmitConceptInternallyAsync(Fixture fixture)
    {
        using var create = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews", new
            {
                stage = "Concept",
                title = "Phương án vòng nội bộ",
                recipientUserIds = new[] { fixture.RecipientUserId },
                projectDocumentIds = new[] { fixture.DocumentId, fixture.PerspectiveDocumentId },
                conceptRevisionId = fixture.ConceptRevisionId,
            });
        create.EnsureSuccessStatusCode();
        var review = await ReadJsonAsync(create);
        var reviewId = review.GetProperty("id").GetInt32();
        using var submit = await SendWithKeyAsync(HttpMethod.Post,
            $"/api/design-projects/{fixture.DesignProjectId}/reviews/{reviewId}/submit-internal",
            new { rowVersion = review.GetProperty("rowVersion").GetString() });
        submit.StatusCode.Should().Be(HttpStatusCode.OK, await submit.Content.ReadAsStringAsync());
        return (reviewId, await ReadJsonAsync(submit));
    }

    private async Task<Fixture> CreateFixtureAsync() => await WithDbAsync(async db =>
    {
        var manager = await UserAsync(db, "DESIGN_MANAGER");
        var lead = await UserAsync(db, "DEPT_HEAD:DESIGN");
        var recipient = await UserAsync(db, "SALE");
        var customer = new Customer
        {
            Name = $"Khách hàng hồ sơ thiết kế {Guid.NewGuid():N}",
            Type = CustomerType.Company,
            SourceCode = "referral",
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        var operational = new OperationalProject
        {
            Code = UniqueSlug("OP-DR").ToUpperInvariant(),
            Name = "Nhà máy NICON - trình duyệt Concept",
            CustomerId = customer.Id,
            ProjectManagerUserId = manager.Id,
        };
        db.OperationalProjects.Add(operational);
        await db.SaveChangesAsync();
        var designProject = new DesignProject
        {
            OperationalProjectId = operational.Id,
            ProjectCode = UniqueSlug("DP-DR").ToUpperInvariant(),
            Name = "Thiết kế nhà máy NICON",
            CustomerId = customer.Id,
            ProjectManagerUserId = manager.Id,
            DesignLeadUserId = lead.Id,
            CurrentStage = DesignProjectStage.Concept,
        };
        db.DesignProjects.Add(designProject);
        var assignee = Member(operational.Id, manager.Id, manager.Id, "Kiến trúc sư");
        assignee.Roles.Add(new OperationalProjectMemberRole
        {
            RoleCode = ProjectTeamRoleCode.Architect,
            Scope = ProjectRoleScope.Project,
            StartedAt = assignee.StartedAt,
        });
        var approver = Member(operational.Id, lead.Id, manager.Id, "Design Lead");
        approver.Roles.Add(new OperationalProjectMemberRole
        {
            RoleCode = ProjectTeamRoleCode.DesignLead,
            Scope = ProjectRoleScope.Project,
            StartedAt = approver.StartedAt,
        });
        db.OperationalProjectMembers.AddRange(assignee, approver);
        await db.SaveChangesAsync();
        var phase = new DesignSchedulePhase
        {
            OperationalProjectId = operational.Id,
            DesignProjectId = designProject.Id,
            Code = DesignSchedulePhaseCode.Concept,
            PlannedStart = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-7)),
            PlannedEnd = DateOnly.FromDateTime(DateTime.UtcNow),
            Status = DesignScheduleStatus.Completed,
            ProgressPercent = 100,
            Weight = 100,
            CreatedByUserId = manager.Id,
            UpdatedByUserId = manager.Id,
        };
        var concept = new ConceptOption
        {
            DesignProjectId = designProject.Id,
            Name = "Phương án Concept R01",
            Status = ConceptOptionStatus.Drafting,
            CreatedByUserId = manager.Id,
            UpdatedByUserId = manager.Id,
        };
        db.AddRange(phase, concept);
        await db.SaveChangesAsync();
        db.DesignScheduleTasks.Add(new DesignScheduleTask
        {
            OperationalProjectId = operational.Id,
            DesignProjectId = designProject.Id,
            PhaseId = phase.Id,
            Code = "CON-ARC-001",
            Name = "Hoàn thiện Concept kiến trúc",
            DepartmentCode = "DESIGN",
            AssigneeMemberId = assignee.Id,
            ApproverMemberId = approver.Id,
            PlannedStart = phase.PlannedStart,
            PlannedEnd = phase.PlannedEnd,
            ActualEnd = phase.PlannedEnd,
            Status = DesignScheduleStatus.Completed,
            ApprovalStatus = DesignTaskApprovalStatus.Approved,
            ProgressPercent = 100,
            Weight = 100,
            CreatedByUserId = manager.Id,
            UpdatedByUserId = manager.Id,
        });
        var document = new ProjectDocument
        {
            OperationalProjectId = operational.Id,
            Category = ProjectDocumentCategory.DesignConcept,
            SourceModule = ProjectDocumentSourceModule.Design,
            SourceEntityType = nameof(ConceptOption),
            SourceRecordId = concept.Id,
            LocalPath = $"/files/project-documents/concept-{Guid.NewGuid():N}.pdf",
            OriginalFileName = "NICON-Concept-R01.pdf",
            ContentType = "application/pdf",
            Sha256 = new string('a', 64),
            SyncStatus = ProjectDocumentSyncStatus.Synced,
            CreatedByUserId = manager.Id,
            UpdatedByUserId = manager.Id,
        };
        db.ProjectDocuments.Add(document);
        await db.SaveChangesAsync();
        var perspective = new ProjectDocument
        {
            OperationalProjectId = operational.Id,
            Category = ProjectDocumentCategory.DesignConcept,
            SourceModule = ProjectDocumentSourceModule.Design,
            SourceEntityType = nameof(ConceptOption),
            SourceRecordId = concept.Id,
            LocalPath = $"/files/project-documents/concept-perspective-{Guid.NewGuid():N}.jpg",
            OriginalFileName = "NICON-Concept-phoi-canh.jpg",
            ContentType = "image/jpeg",
            Sha256 = new string('b', 64),
            SyncStatus = ProjectDocumentSyncStatus.Synced,
            CreatedByUserId = manager.Id,
            UpdatedByUserId = manager.Id,
        };
        db.ProjectDocuments.Add(perspective);
        await db.SaveChangesAsync();
        var acceptance = new ProjectDocument
        {
            OperationalProjectId = operational.Id,
            Category = ProjectDocumentCategory.DesignConcept,
            SourceModule = ProjectDocumentSourceModule.Design,
            SourceEntityType = nameof(ConceptOption),
            SourceRecordId = concept.Id,
            LocalPath = $"/files/project-documents/TK-M03-{Guid.NewGuid():N}.pdf",
            OriginalFileName = "TK-M03-Concept-NICON-da-ky.pdf",
            ContentType = "application/pdf",
            Sha256 = new string('c', 64),
            SyncStatus = ProjectDocumentSyncStatus.Synced,
            CreatedByUserId = manager.Id,
            UpdatedByUserId = manager.Id,
        };
        db.ProjectDocuments.Add(acceptance);
        await db.SaveChangesAsync();
        var revision = new ConceptRevision
        {
            ConceptOptionId = concept.Id,
            Number = 0,
            CreatedByUserId = manager.Id,
            Artifacts =
            [
                new ConceptArtifact { ProjectDocumentId = document.Id, Kind = ConceptArtifactKind.Presentation, CreatedByUserId = manager.Id },
                new ConceptArtifact { ProjectDocumentId = perspective.Id, Kind = ConceptArtifactKind.Perspective, CreatedByUserId = manager.Id },
            ],
            Waivers =
            [
                new ConceptChecklistWaiver { Kind = ConceptArtifactKind.SiteRoofPlan, Reason = "Không áp dụng trong fixture review", CreatedByUserId = manager.Id },
                new ConceptChecklistWaiver { Kind = ConceptArtifactKind.FloorPlan, Reason = "Không áp dụng trong fixture review", CreatedByUserId = manager.Id },
                new ConceptChecklistWaiver { Kind = ConceptArtifactKind.Section, Reason = "Không áp dụng trong fixture review", CreatedByUserId = manager.Id },
            ],
        };
        db.ConceptRevisions.Add(revision);
        await db.SaveChangesAsync();
        return new Fixture(designProject.Id, concept.Id, recipient.Id, document.Id, perspective.Id,
            acceptance.Id, revision.Id);
    });

    private static OperationalProjectMember Member(int projectId, int userId, int actorId, string position) => new()
    {
        OperationalProjectId = projectId,
        UserId = userId,
        Position = position,
        StartedAt = DateTime.UtcNow.AddDays(-1),
        CreatedByUserId = actorId,
        UpdatedByUserId = actorId,
    };

    private static Task<ApplicationUser> UserAsync(NihomeBackend.Data.AppDbContext db, string roleCode) =>
        db.Users.SingleAsync(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[roleCode]);

    private async Task<HttpResponseMessage> SendWithKeyAsync(HttpMethod method, string uri, object body, string? key = null)
    {
        using var request = new HttpRequestMessage(method, uri) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString("N"));
        return await Client.SendAsync(request);
    }

    private sealed record Fixture(int DesignProjectId, int ConceptOptionId, int RecipientUserId, long DocumentId,
        long PerspectiveDocumentId, long AcceptanceDocumentId, int ConceptRevisionId);
}
