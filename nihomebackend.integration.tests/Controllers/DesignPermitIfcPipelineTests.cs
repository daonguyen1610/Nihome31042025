using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class DesignPermitIfcPipelineTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Concept_ToPermitTracking_AndIfcReceipt_PreservesGatesAndRevisionHistory(bool needsCorrection)
    {
        // Customer/project/team are foundation data. The design workspace is
        // created explicitly after signing; contract execution must preserve it
        // and must not create a duplicate.
        // Permit tracking shares the project; automatic Basic-document transfer
        // is not implemented.
        var fixture = await SeedFoundationAsync();
        await CreateApprovedFinanceReviewAsync(fixture.OperationalProjectId,
            "FinanceCommercialReview", quoteId: fixture.QuoteId);
        await LoginAsync("DEPT_HEAD:CRM");
        var contract = await PostAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId = fixture.CustomerId,
            operationalProjectId = fixture.OperationalProjectId,
            direction = "Upstream",
            quoteId = fixture.QuoteId,
            type = "DesignAndBuild",
            value = 850000000m,
            scopeOfWork = "Factory design, permits and construction delivery",
        });
        await UploadAsync($"/api/contracts/{Id(contract)}/attachments", "Signed factory design and build contract", "SignedScan");
        contract = await PostAsync($"/api/contracts/{Id(contract)}/transition", new
        {
            newStatus = "Signed",
            rowVersion = await ApproveContractReviewAsync(Id(contract)),
        });
        await LoginAsync("SUPER_ADMIN");
        var design = await PostAsync("/api/design-projects", new
        {
            operationalProjectId = fixture.OperationalProjectId,
            customerId = fixture.CustomerId,
            contractId = Id(contract),
            name = "Factory design workspace",
        });
        var projectId = Id(design);
        // Chủ nhiệm and PM chính of the dossier, two people other than the design head who sends the packet.
        await WithDbAsync(db => IfcApprovalTestHelper.AssignApproversAsync(db, projectId));
        var legalUsers = await WithDbAsync(async db => new
        {
            LegalLeadId = await db.Users.Where(user => user.PhoneNumber ==
                    TestDataSeeder.BusinessRolePhonesByCode["LEGAL_OFFICER"])
                .Select(user => user.Id).SingleAsync(),
            AssigneeId = await db.Users.Where(user => user.PhoneNumber ==
                    TestDataSeeder.BusinessRolePhonesByCode["DESIGN_MANAGER"])
                .Select(user => user.Id).SingleAsync(),
        });
        await WithDbAsync(async db =>
        {
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = fixture.OperationalProjectId,
                UserId = legalUsers.LegalLeadId,
                Position = "LEGAL_OFFICER",
                StartedAt = DateTime.UtcNow.AddDays(-1),
                CreatedByUserId = legalUsers.LegalLeadId,
                UpdatedByUserId = legalUsers.LegalLeadId,
                Roles = [new() { RoleCode = ProjectTeamRoleCode.LegalOfficer, StartedAt = DateTime.UtcNow.AddDays(-1) }],
            });
            await db.SaveChangesAsync();
        });
        await LoginAsync("PM");
        var legalTemplate = await SeedPublishedLegalTemplateAsync();
        contract = await PostWithIdempotencyAsync($"/api/contracts/{Id(contract)}/activate-with-legal", new
        {
            templateId = legalTemplate.Id,
            templateRowVersion = legalTemplate.RowVersion,
            legalLeadUserId = legalUsers.LegalLeadId,
            plannedStart = DateTime.UtcNow.Date,
            plannedEnd = DateTime.UtcNow.Date.AddMonths(6),
            rowVersion = contract.GetProperty("rowVersion").GetString(),
            permits = new[]
            {
                new
                {
                    permitTypeCode = "gpxd",
                    issuingAgency = "Sở Xây dựng",
                    assigneeUserId = legalUsers.AssigneeId,
                    approverUserId = legalUsers.LegalLeadId,
                    plannedStart = DateTime.UtcNow.Date,
                    plannedEnd = DateTime.UtcNow.Date.AddMonths(3),
                    predecessorPermitTypeCodes = Array.Empty<string>(),
                },
            },
        });
        contract = contract.GetProperty("contract");
        var contractId = Id(contract);
        (await WithDbAsync(db => db.DesignProjects.CountAsync(p => p.ContractId == contractId))).Should().Be(1);
        await LoginAsync("PM");
        var checklist = await GetAsync($"/api/permits?designProjectId={projectId}&pageSize=100");
        checklist.GetProperty("items").GetArrayLength().Should().BeGreaterThan(0);
        var permitId = Id(checklist.GetProperty("items")[0]);
        var permitCount = checklist.GetProperty("items").GetArrayLength();
        var retiredEnsure = await Client.PostAsync($"/api/permits/design-project/{projectId}/ensure", null);
        retiredEnsure.StatusCode.Should().Be(HttpStatusCode.Gone);
        (await GetAsync($"/api/permits?designProjectId={projectId}&pageSize=100"))
            .GetProperty("items").GetArrayLength().Should().Be(permitCount);

        await LoginAsync("DESIGN_MANAGER");
        await RejectAsync("/api/basic-design-docs", new { designProjectId = projectId, disciplineCode = "architecture", title = "Premature basic drawing" }, HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.BasicDesignDocs.CountAsync(d => d.DesignProjectId == projectId))).Should().Be(0);
        var concept = await PostAsync("/api/concept-options", new { designProjectId = projectId, name = "Factory layout with separated loading access" });
        var alternative = await PostAsync("/api/concept-options", new { designProjectId = projectId, name = "Alternative central loading access" });
        var conceptPath = $"/api/concept-options/{Id(concept)}";
        if (needsCorrection)
        {
            var response = await Client.PutAsJsonAsync(conceptPath, new { name = "Factory layout with revised fire access", description = "Client requested a separate emergency entrance." });
            response.EnsureSuccessStatusCode();
        }
        await RejectAsync(conceptPath + "/status", new { status = "Finalized" }, HttpStatusCode.NotFound);
        (await GetAsync(conceptPath)).GetProperty("status").GetString().Should().Be("Drafting");
        await AssertStageAsync(projectId, DesignProjectStage.Concept);
        await ApproveReviewAsync(projectId, DesignReviewStage.Concept, Id(concept));
        await LoginAsync("DEPT_HEAD:DESIGN");
        await StatusAsync(conceptPath, "Finalized");
        await AssertStageAsync(projectId, DesignProjectStage.BasicDesign);
        (await GetAsync($"/api/concept-options/{Id(alternative)}")).GetProperty("status").GetString().Should().Be("Discarded");

        var basicIds = new List<int>();
        foreach (var discipline in new[] { "architecture", "structure", "mep" })
        {
            await LoginAsync("DESIGN_MANAGER");
            var basic = await PostAsync("/api/basic-design-docs", new { designProjectId = projectId, disciplineCode = discipline, title = $"Factory permit {discipline}" });
            var basicId = Id(basic);
            basicIds.Add(basicId);
            var path = $"/api/basic-design-docs/{basicId}";
            await UploadAsync(path + "/upload", $"Approved basis: {discipline}");
            await StatusAsync(path, "SubmittedForReview");
            await RejectAsync(path + "/status", new { status = "InternallyApproved" }, HttpStatusCode.NotFound);
            (await WithDbAsync(db => db.BasicDesignDocs.SingleAsync(d => d.Id == basicId))).Status.Should().Be(BasicDesignDocStatus.SubmittedForReview);
            await LoginAsync("DEPT_HEAD:DESIGN");
            if (needsCorrection && discipline == "architecture")
            {
                await StatusAsync(path, "InProgress");
                await LoginAsync("DESIGN_MANAGER");
                await PostAsync("/api/drawing-revisions", new { targetType = "BasicDesignDoc", targetId = basicId, reasonCode = "client-request", note = "Revise emergency entrance clearance for permit submission." });
                await StatusAsync(path, "SubmittedForReview");
                await LoginAsync("DEPT_HEAD:DESIGN");
            }
            await StatusAsync(path, "InternallyApproved");
            if (discipline == "architecture")
            {
                await RejectAsync($"/api/basic-design-docs/design-project/{projectId}/unlock-shop-drawing", null, HttpStatusCode.BadRequest);
                await AssertStageAsync(projectId, DesignProjectStage.BasicDesign);
            }
            await StatusAsync(path, "SubmittedForPermit");
        }

        // Legal/PM upload is explicit: there is currently no automatic transfer
        // of the approved Basic file or a FK from permit to Basic document.
        await LoginAsync("PM");
        await PatchPermitAsync(permitId, "Preparing");
        await UploadAsync($"/api/permits/{permitId}/documents/SubmittedPackage", "Factory permit submission package");
        await PatchPermitAsync(permitId, "Submitted");
        if (needsCorrection)
        {
            await PatchPermitAsync(permitId, "NeedMoreDocs");
            await UploadAsync($"/api/permits/{permitId}/documents/SubmittedPackage", "Corrected factory permit submission package");
            await PatchPermitAsync(permitId, "Submitted");
        }
        await PatchPermitAsync(permitId, "UnderReview");
        await UploadAsync($"/api/permits/{permitId}/documents/IssuedPermit", "Issued factory permit scan");
        await PatchPermitAsync(permitId, "Issued");
        var permit = await GetAsync($"/api/permits/{permitId}");
        permit.GetProperty("designProjectId").GetInt32().Should().Be(projectId);
        var fileName = Path.GetFileName(permit.GetProperty("issuedFilePath").GetString()!);
        var content = await Client.GetAsync($"/api/permits/{permitId}/documents/{fileName}/content");
        content.EnsureSuccessStatusCode();
        (await content.Content.ReadAsStringAsync()).Should().Be("Issued factory permit scan");
        await LoginAsync("SALE");
        (await Client.PatchAsJsonAsync($"/api/permits/{permitId}", new { status = "Rejected" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await WithDbAsync(db => db.PermitChecklistItems.SingleAsync(p => p.Id == permitId))).Status.Should().Be(PermitStatus.Issued);

        await LoginAsync("DEPT_HEAD:DESIGN");
        foreach (var basicId in basicIds) await StatusAsync($"/api/basic-design-docs/{basicId}", "PermitApproved");
        await ApproveReviewAsync(projectId, DesignReviewStage.BasicDesign, basicIds.ToArray());
        await PostAsync($"/api/basic-design-docs/design-project/{projectId}/unlock-shop-drawing");
        await AssertStageAsync(projectId, DesignProjectStage.ShopDrawing);
        var release = await PostAsync("/api/ifc-releases", new { designProjectId = projectId, title = "Factory construction issue 01" });
        var releasePath = $"/api/ifc-releases/{Id(release)}";
        var releaseId = Id(release);
        await RefuseSubmitAsync(releaseId);
        (await GetAsync(releasePath)).GetProperty("status").GetString().Should().Be("Draft");

        await LoginAsync("DESIGN_MANAGER");
        var shop = await PostAsync("/api/shop-drawings", new { designProjectId = projectId, disciplineCode = "architecture", constructionItem = "Factory emergency entrance", title = "Entrance reinforcement detail" });
        var shopId = Id(shop);
        var shopPath = $"/api/shop-drawings/{shopId}";
        await UploadAsync(shopPath + "/upload", "Factory construction detail PDF");
        var firstRevision = await RevisionAsync(shopId, "Initial coordinated construction detail.");
        await RejectAsync("/api/drawing-revisions", new { targetType = "ShopDrawing", targetId = shopId, reasonCode = "client-request", note = " " }, HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.DrawingRevisions.CountAsync(r => r.TargetType == DrawingRevisionTargetType.ShopDrawing && r.TargetId == shopId))).Should().Be(1);
        await StatusAsync(shopPath, "InReview");
        await LoginAsync("DEPT_HEAD:DESIGN");
        await RejectAsync(releasePath + "/items", new { shopDrawingIds = new[] { shopId } }, HttpStatusCode.BadRequest);
        (await GetAsync(releasePath)).GetProperty("items").GetArrayLength().Should().Be(0);
        if (needsCorrection)
        {
            await StatusAsync(shopPath, "Drafting");
            await LoginAsync("DESIGN_MANAGER");
            var revision = await RevisionAsync(shopId, "Resolve MEP clearance conflict before IFC issue.");
            revision.GetProperty("revisionNumber").GetInt32().Should().Be(2);
            (await GetAsync($"/api/drawing-revisions/{Id(firstRevision)}")).GetProperty("isCurrent").GetBoolean().Should().BeFalse();
            await StatusAsync(shopPath, "InReview");
            await LoginAsync("DEPT_HEAD:DESIGN");
        }
        await StatusAsync(shopPath, "Approved");
        await ApproveReviewAsync(projectId, DesignReviewStage.ShopDrawing, shopId);
        await RejectAsync(shopPath + "/status", new { status = "Released" }, HttpStatusCode.BadRequest);
        (await GetAsync(shopPath)).GetProperty("status").GetString().Should().Be("Approved");
        await PostAsync(releasePath + "/items", new { shopDrawingIds = new[] { shopId } });
        await RefuseSubmitAsync(releaseId);
        release = await PostAsync(releasePath + "/recipients", new { name = "Factory site construction team", recipientTypeCode = "main-contractor" });
        var recipientId = Id(release.GetProperty("recipients")[0]);
        await RejectAsync(releasePath + $"/recipients/{recipientId}/acknowledge", new { acknowledgementNote = "Too early" }, HttpStatusCode.BadRequest);
        (await GetAsync(releasePath)).GetProperty("recipients")[0].GetProperty("isAcknowledged").GetBoolean().Should().BeFalse();
        // The one-step release route is gone; the packet path still exists for GET and PUT, so POST is not allowed.
        (await Client.PostAsync(releasePath + "/release", null)).StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
        (await GetAsync(releasePath)).GetProperty("status").GetString().Should().Be("Draft");
        // The design head sends, the Chủ nhiệm checks, the PM approves last and issues the packet.
        await IfcApprovalTestHelper.ReleaseThroughApprovalAsync(Client, Factory.Services, releaseId);
        release = await GetAsync(releasePath);
        release.GetProperty("status").GetString().Should().Be("Released");
        release.GetProperty("issuedByUserId").GetInt32()
            .Should().Be(await WithDbAsync(db => PendingApprovalFixture.UserIdAsync(db, IfcApprovalTestHelper.ProjectManager)));
        var releaseDate = release.GetProperty("releaseDate").GetString();
        await RefuseSubmitAsync(releaseId);
        (await GetAsync(releasePath)).GetProperty("releaseDate").GetString().Should().Be(releaseDate);
        await LoginAsync("PM");
        release = await PostAsync(releasePath + $"/recipients/{recipientId}/acknowledge", new { acknowledgementNote = "Site team confirms construction issue 01 received." });
        release.GetProperty("recipients")[0].GetProperty("isAcknowledged").GetBoolean().Should().BeTrue();
        (await GetAsync(shopPath)).GetProperty("status").GetString().Should().Be("Released");
        await WithDbAsync(async db =>
        {
            (await db.ShopDrawings.SingleAsync(d => d.Id == shopId)).Status.Should().Be(ShopDrawingStatus.Released);
            var revisions = await db.DrawingRevisions.Where(r => r.TargetType == DrawingRevisionTargetType.ShopDrawing && r.TargetId == shopId).ToListAsync();
            revisions.Should().HaveCount(needsCorrection ? 2 : 1);
            revisions.Should().ContainSingle(r => r.IsCurrent);
            (await db.DesignProjects.SingleAsync(p => p.Id == projectId)).OperationalProjectId.Should().Be(fixture.OperationalProjectId);
        });
    }

    /// <summary>The design head tries to send the packet and is refused; the packet stays as it was.</summary>
    private async Task RefuseSubmitAsync(int releaseId)
    {
        using var response = await IfcApprovalTestHelper.StepAsync(Client, Factory.Services,
            IfcApprovalTestHelper.Preparer, releaseId, "submit");
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
    }

    private Task LoginAsync(string role) => AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));
    private static int Id(JsonElement value) => value.GetProperty("id").GetInt32();
    private async Task<JsonElement> GetAsync(string path)
    {
        var response = await Client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        return await ReadJsonAsync(response);
    }
    private async Task<JsonElement> PostAsync(string path, object? body = null)
    {
        var response = body is null ? await Client.PostAsync(path, null) : await Client.PostAsJsonAsync(path, body);
        response.IsSuccessStatusCode.Should().BeTrue($"POST {path}: {await response.Content.ReadAsStringAsync()}");
        return await ReadJsonAsync(response);
    }
    private async Task<JsonElement> PostWithIdempotencyAsync(string path, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        var response = await Client.SendAsync(request);
        response.IsSuccessStatusCode.Should().BeTrue($"POST {path}: {await response.Content.ReadAsStringAsync()}");
        return await ReadJsonAsync(response);
    }
    private async Task RejectAsync(string path, object? body, HttpStatusCode expected)
    {
        var response = body is null ? await Client.PostAsync(path, null) : await Client.PostAsJsonAsync(path, body);
        response.StatusCode.Should().Be(expected, $"POST {path}: {await response.Content.ReadAsStringAsync()}");
    }
    private Task<JsonElement> StatusAsync(string path, string status) => PostAsync(path + "/status", new { status });
    private Task<JsonElement> RevisionAsync(int shopId, string note) => PostAsync("/api/drawing-revisions", new { targetType = "ShopDrawing", targetId = shopId, reasonCode = "client-request", note });
    private async Task AssertStageAsync(int projectId, DesignProjectStage stage) =>
        (await WithDbAsync(db => db.DesignProjects.SingleAsync(p => p.Id == projectId))).CurrentStage.Should().Be(stage);

    private async Task ApproveReviewAsync(int projectId, DesignReviewStage stage, params int[] sourceRecordIds)
    {
        await CreateClientApprovedDesignReviewAsync(projectId, stage, sourceRecordIds);
        if (stage != DesignReviewStage.ShopDrawing) return;
        // The upload endpoint already registers the real primary bytes. Approve
        // that source document, not the generic helper's synthetic PDF hash.
        await WithDbAsync(async db =>
        {
            var review = await db.DesignReviews.Include(x => x.Documents).ThenInclude(x => x.ProjectDocument)
                .Where(x => x.DesignProjectId == projectId && x.Stage == stage)
                .OrderByDescending(x => x.RevisionNumber).FirstAsync();
            foreach (var snapshot in review.Documents.ToList())
            {
                var drawing = await db.ShopDrawings.SingleAsync(x => x.Id == snapshot.SourceRecordIdSnapshot);
                var primary = await db.ProjectDocuments.SingleAsync(x => x.SourceEntityType == nameof(ShopDrawing) &&
                    x.SourceRecordId == drawing.Id && x.SourceSlot == "file" && x.LocalPath == drawing.FilePath);
                primary.SyncStatus = ProjectDocumentSyncStatus.Synced;
                primary.DesiredOperation = ProjectDocumentDesiredOperation.None;
                db.DesignReviewDocuments.Remove(snapshot);
                db.ProjectDocuments.Remove(snapshot.ProjectDocument);
                review.Documents.Add(new DesignReviewDocument
                {
                    ProjectDocumentId = primary.Id,
                    SourceEntityTypeSnapshot = nameof(ShopDrawing),
                    SourceRecordIdSnapshot = drawing.Id,
                    Sha256Snapshot = primary.Sha256,
                });
            }
            await db.SaveChangesAsync();
        });
    }

    private async Task UploadAsync(string path, string contents, string? kind = null)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(contents));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "factory-design.pdf");
        if (kind is not null) form.Add(new StringContent(kind), "kind");
        (await Client.PostAsync(path, form)).EnsureSuccessStatusCode();
    }
    private async Task PatchPermitAsync(int id, string status)
    {
        var response = await Client.PatchAsJsonAsync($"/api/permits/{id}", new
        {
            status,
            submittedAt = status == "Submitted" ? DateTime.UtcNow : (DateTime?)null,
            issuedAt = status == "Issued" ? DateTime.UtcNow : (DateTime?)null,
            agencyRequest = status == "NeedMoreDocs" ? "Bổ sung hồ sơ theo yêu cầu" : null,
            needsDrawingRevision = status == "NeedMoreDocs" ? false : (bool?)null,
        });
        response.IsSuccessStatusCode.Should().BeTrue(
            $"PATCH /api/permits/{id} to {status}: {await response.Content.ReadAsStringAsync()}");
        (await ReadJsonAsync(response)).GetProperty("status").GetString().Should().Be(status);
    }
    private async Task<(int CustomerId, int OperationalProjectId, int LeadId, int QuoteId)> SeedFoundationAsync() =>
        await WithDbAsync(async db =>
        {
            var roleIds = new Dictionary<string, int>();
            foreach (var role in new[] { "PM", "DESIGN_MANAGER", "DEPT_HEAD:DESIGN" })
                roleIds[role] = await db.Users.Where(u => u.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[role]).Select(u => u.Id).SingleAsync();
            var customer = new Customer { Name = UniqueSlug("Factory design customer"), SourceCode = "referral", Type = CustomerType.Company, RelationshipStatus = CustomerRelationshipStatus.Signed, TaxId = "0312345678", Address = "15 Industrial Park Road", RepresentativeName = "Nguyen Minh An", Contacts = [new() { FullName = "Nguyen Minh An", Phone = "0912345678", Email = "an@example.com", IsPrimary = true, IsLegalRepresentative = true }] };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            var operational = new OperationalProject { Code = UniqueSlug("PJ-DESIGN-PIPE"), Name = "Factory permit and construction design", CustomerId = customer.Id, ProjectManagerUserId = roleIds["PM"] };
            db.OperationalProjects.Add(operational);
            await db.SaveChangesAsync();
            var opportunity = new Opportunity
            {
                Name = "Factory design and construction opportunity",
                CustomerId = customer.Id,
                OperationalProjectId = operational.Id,
                Stage = OpportunityStage.Proposal,
            };
            var quote = new Quote
            {
                Code = UniqueSlug("QT-DESIGN-PIPE"),
                Opportunity = opportunity,
                Customer = opportunity.Customer,
                CustomerId = opportunity.CustomerId,
                OperationalProjectId = operational.Id,
                Status = QuoteStatus.Approved,
            };
            db.Quotes.Add(quote);
            await db.SaveChangesAsync();
            foreach (var member in new[] { ("PM", ProjectTeamRoleCode.ProjectManager), ("DEPT_HEAD:DESIGN", ProjectTeamRoleCode.DesignLead), ("DESIGN_MANAGER", ProjectTeamRoleCode.Architect) })
                db.OperationalProjectMembers.Add(new OperationalProjectMember
                {
                    OperationalProjectId = operational.Id,
                    UserId = roleIds[member.Item1],
                    Position = member.Item1,
                    StartedAt = DateTime.UtcNow.AddDays(-1),
                    CreatedByUserId = roleIds["PM"],
                    UpdatedByUserId = roleIds["PM"],
                    Roles = [new() { RoleCode = member.Item2, Scope = ProjectRoleScope.Project, StartedAt = DateTime.UtcNow.AddDays(-1) }],
                });
            await db.SaveChangesAsync();
            return (customer.Id, operational.Id, roleIds["DEPT_HEAD:DESIGN"], quote.Id);
        });
}
