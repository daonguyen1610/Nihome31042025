using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Constants;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Controllers;

[ApiController, Authorize]
[Route("api/operational-projects/{projectId:int}/construction")]
[Route("api/v1/operational-projects/{projectId:int}/construction")]
public sealed class ConstructionOperationsController(
    IConstructionOperationsService service,
    ISiteRecordArchiveService archive,
    IQaQcAcceptanceService acceptance,
    IBoqComparisonService boqComparison,
    IQuantityPlanService plans,
    IApprovalDelegationService delegations,
    IProjectAccessService access,
    IPermissionService permissions,
    IAuditLogger audit) : ControllerBase
{
    [HttpGet("site-organization"), RequirePermission("operations.projects", "view")]
    public Task<IActionResult> SiteOrganization(int projectId, CancellationToken ct) =>
        ReadSitePreparationDocument(projectId, safetyPlan: false, content: false, ct);

    [HttpGet("site-organization/content"), RequirePermission("operations.projects", "view")]
    public Task<IActionResult> SiteOrganizationContent(int projectId, CancellationToken ct) =>
        ReadSitePreparationDocument(projectId, safetyPlan: false, content: true, ct);

    [HttpGet("safety-plan"), RequirePermission("construction.hse", "view")]
    public Task<IActionResult> SafetyPlan(int projectId, CancellationToken ct) =>
        ReadSitePreparationDocument(projectId, safetyPlan: true, content: false, ct);

    [HttpGet("safety-plan/content"), RequirePermission("construction.hse", "view")]
    public Task<IActionResult> SafetyPlanContent(int projectId, CancellationToken ct) =>
        ReadSitePreparationDocument(projectId, safetyPlan: true, content: true, ct);

    private async Task<IActionResult> ReadSitePreparationDocument(int projectId, bool safetyPlan, bool content, CancellationToken ct)
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        if (!int.TryParse(raw, out var userId)) return Unauthorized();
        if (!await access.CanViewOperationalProjectDirectlyAsync(userId, projectId, ct)) return NotFound();
        ProjectDocumentDownload? file;
        bool? approved;
        try
        {
            (file, approved) = await service.GetSitePreparationDocumentAsync(projectId, userId, safetyPlan, ct);
        }
        catch (ProjectDocumentFileMissingException exception)
        {
            if (content) return Conflict(new { code = "DRIVE_FILE_MISSING", message = exception.Message });
            file = null;
            approved = safetyPlan ? false : null;
        }
        if (!content) return Ok(new { fileName = file?.OriginalFileName, canOpen = file is not null, approved });
        if (file is null) return NotFound();
        Response.ContentType = file.ContentType;
        Response.Headers.ContentDisposition = new System.Net.Http.Headers.ContentDispositionHeaderValue("attachment")
        { FileNameStar = file.OriginalFileName }.ToString();
        await file.WriteToAsync(Response.Body, ct);
        return new EmptyResult();
    }

    [HttpGet("preparation"), RequirePermission("construction.cm-preparation", "view")]
    public Task<IActionResult> GetPreparation(int projectId, CancellationToken ct) =>
        RunOptional(projectId, uid => service.GetPreparationAsync(projectId, ct));

    [HttpPut("preparation"), RequirePermission("construction.cm-preparation", "manage"), Idempotency("construction.preparation.upsert", requireKey: true)]
    public async Task<IActionResult> PutPreparation(int projectId, UpsertConstructionPreparationRequest request, CancellationToken ct)
    { request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion); return await Run(projectId, uid => service.UpsertPreparationAsync(projectId, request, uid, ct)); }

    [HttpPost("readiness/evaluate"), RequirePermission("construction.cm-preparation", "manage"), Idempotency("construction.readiness.evaluate", requireKey: true)]
    public Task<IActionResult> Evaluate(int projectId, ProcurementTransitionRequest request, CancellationToken ct)
    { request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion); return Run(projectId, uid => service.EvaluateReadinessAsync(projectId, request.RowVersion, uid, ct)); }

    [HttpPost("readiness/start"), RequirePermission("construction.cm-preparation", "start"), Idempotency("construction.readiness.start", requireKey: true)]
    public Task<IActionResult> Start(int projectId, ProcurementTransitionRequest request, CancellationToken ct)
    { request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion); return Run(projectId, uid => service.StartAsync(projectId, request.RowVersion, uid, ct)); }

    [HttpGet("resource-requests"), RequirePermission("construction.resource-request", "view")]
    public Task<IActionResult> Resources(int projectId, CancellationToken ct, [FromQuery] int? page = null,
        [FromQuery] int? recordId = null, [FromQuery] int? contractId = null, [FromQuery] string? search = null,
        [FromQuery] ConstructionReviewStatus? status = null, [FromQuery] ConstructionResourceType? resourceType = null, [FromQuery] bool archived = false) =>
        Run(projectId, async uid =>
        {
            var paginate = archived || page.HasValue || recordId.HasValue || contractId.HasValue ||
                search is not null || status.HasValue || resourceType.HasValue;
            var pagination = paginate
                ? new ConstructionProjectPage
                {
                    Number = page ?? 1,
                    Archived = archived,
                    Id = recordId,
                    ContractId = contractId,
                    Search = search,
                    ResourceStatus = status,
                    ResourceType = resourceType,
                }
                : null;
            var items = await service.ListResourcesAsync(projectId, ct, uid, pagination);
            if (pagination is not null)
                Response.Headers["X-Total-Count"] = pagination.Total.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return items;
        });
    [HttpGet("resource-references"), RequirePermission("construction.resource-request", "view")]
    public Task<IActionResult> ResourceReferences(int projectId, CancellationToken ct) =>
        Run(projectId, uid => service.GetResourceReferencesAsync(projectId, ct));
    [HttpGet("resource-requests/{id:int}"), RequirePermission("construction.resource-request", "view")]
    public Task<IActionResult> Resource(int projectId, int id, CancellationToken ct) => Run(projectId, uid => service.GetResourceAsync(projectId, id, ct));
    [HttpGet("resource-requests/{id:int}/slip"), RequirePermission("construction.resource-request", "view")]
    public async Task<IActionResult> ExportResourceSlip(int projectId, int id, CancellationToken ct)
    {
        var result = await Run(projectId, _ => service.ExportMaterialResourceAsync(projectId, id, ct));
        return result is OkObjectResult { Value: MaterialSampleRegisterExport slip }
            ? File(slip.Content, slip.ContentType, slip.FileName)
            : result;
    }

    [HttpPost("resource-requests"), RequirePermission("construction.resource-request", "view"), Idempotency("construction.resource-request.create", requireKey: true)]
    public Task<IActionResult> CreateResource(int projectId, UpsertConstructionResourceRequest request, CancellationToken ct) => RunManage(projectId, "construction.resource-request", (uid, _) => service.CreateResourceAsync(projectId, request, uid, ct), true);
    [HttpPut("resource-requests/{id:int}"), RequirePermission("construction.resource-request", "view"), Idempotency("construction.resource-request.update", requireKey: true)]
    public Task<IActionResult> UpdateResource(int projectId, int id, UpsertConstructionResourceRequest request, CancellationToken ct)
    { request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion); return RunManage(projectId, "construction.resource-request", (uid, supervisor) => service.UpdateResourceAsync(projectId, id, request, uid, ct, supervisor)); }
    [HttpPost("resource-requests/{id:int}/submit"), RequirePermission("construction.resource-request", "view"), Idempotency("construction.resource-request.submit", requireKey: true)]
    public Task<IActionResult> SubmitResource(int projectId, int id, ProcurementTransitionRequest request, CancellationToken ct)
    { request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion); return RunManage(projectId, "construction.resource-request", (uid, supervisor) => service.SubmitResourceForSiteCheckAsync(projectId, id, request, uid, ct)); }

    [HttpPost("resource-requests/{id:int}/archive"), RequirePermission("construction.resource-request", "archive"), RequirePermission("construction.resource-request", "view")]
    public Task<IActionResult> ArchiveConstructionResourceRequest(int projectId, int id, ArchiveRecordRequest request, CancellationToken ct) =>
        Run(projectId, async uid => await archive.ArchiveAsync<ConstructionResourceRequest>(projectId, id, uid, request.Reason, ct) ? new { id } : null);

    [HttpPost("resource-requests/{id:int}/restore"), RequirePermission("construction.resource-request", "restore"), RequirePermission("construction.resource-request", "view")]
    public Task<IActionResult> RestoreConstructionResourceRequest(int projectId, int id, CancellationToken ct) =>
        Run(projectId, async uid => await archive.RestoreAsync<ConstructionResourceRequest>(projectId, id, uid, ct) ? new { id } : null);

    [HttpGet("resource-requests/{id:int}/deletion-impact"), RequirePermission("construction.resource-request", "purge"), RequirePermission("construction.resource-request", "view")]
    public Task<IActionResult> ConstructionResourceRequestImpact(int projectId, int id, CancellationToken ct) =>
        Run(projectId, _ => archive.ImpactAsync<ConstructionResourceRequest>(projectId, id, ct));

    [HttpDelete("resource-requests/{id:int}"), RequirePermission("construction.resource-request", "purge"), RequirePermission("construction.resource-request", "view")]
    public Task<IActionResult> PurgeConstructionResourceRequest(int projectId, int id, ConfirmDeletionRequest request, CancellationToken ct) =>
        Run(projectId, async uid => await archive.PurgeAsync<ConstructionResourceRequest>(projectId, id, uid, request, ct) ? new { id } : null);
    [HttpGet("resource-requests/{id:int}/boq-excess"), RequirePermission("construction.resource-request", "view")]
    public Task<IActionResult> ResourceBoqExcess(int projectId, int id, CancellationToken ct) =>
        RunManage(projectId, "construction.resource-request", (uid, _) => service.GetResourceBoqExcessAsync(projectId, id, uid, ct));

    [HttpGet("resource-requests/{id:int}/approval-candidates"), RequirePermission("construction.resource-request", "view")]
    public Task<IActionResult> ResourceApprovalCandidates(int projectId, int id, CancellationToken ct) =>
        RunManage(projectId, "construction.resource-request", (uid, _) => service.ResourceApprovalCandidatesAsync(projectId, id, uid, ct));

    [HttpPost("resource-requests/{id:int}/site-check"), RequirePermission("construction.resource-request", "view")]
    [Idempotency("construction.resource-request.site-check", requireKey: true)]
    public Task<IActionResult> CheckResource(int projectId, int id, ProcurementDecisionRequest request, CancellationToken ct) =>
        ReviewResourceAsync(projectId, id, request, true, ct);

    [HttpPost("resource-requests/{id:int}/decision"), RequirePermission("construction.resource-request", "approve")]
    [RequirePermission("construction.resource-request", "view")]
    [Idempotency("construction.resource-request.decision", requireKey: true)]
    public Task<IActionResult> DecideResourceApproval(int projectId, int id, ProcurementDecisionRequest request, CancellationToken ct) =>
        ReviewResourceAsync(projectId, id, request, false, ct);

    private Task<IActionResult> ReviewResourceAsync(int projectId, int id, ProcurementDecisionRequest request, bool siteCheck, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, async uid =>
        {
            var result = await service.ReviewResourceApprovalAsync(projectId, id, request, uid, siteCheck, ct);
            if (result is not null)
                audit.Log(new AuditEvent
                {
                    Action = siteCheck ? "construction.resource-request.site-check" : "construction.resource-request.decision",
                    ResourceType = EntityTypes.ConstructionResourceRequest,
                    ResourceId = id.ToString(),
                    Metadata = new { projectId, request.Approved, request.Reason, result.Status },
                });
            return result;
        });
    }
    [HttpPost("resource-requests/{id:int}/cm-decision"), RequirePermission("construction.resource-request", "cm-review"), Idempotency("construction.resource-request.cm-decision", requireKey: true)]
    public Task<IActionResult> DecideResource(int projectId, int id, CmDecisionRequest request, CancellationToken ct)
    { request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion); return Run(projectId, uid => service.DecideResourceAsync(projectId, id, request, uid, ct)); }

    [HttpGet("qa-qc/templates"), RequirePermission("construction.qa-qc", "view")]
    public Task<IActionResult> Templates(int projectId, CancellationToken ct) => Run(projectId, uid => service.ListTemplatesAsync(ct));
    [HttpPost("qa-qc/templates"), RequirePermission("construction.qa-qc", "template-manage"), Idempotency("construction.qa-qc.template.create", requireKey: true)]
    public Task<IActionResult> CreateTemplate(int projectId, CreateQaQcTemplateRequest request, CancellationToken ct) => Run(projectId, uid => service.CreateTemplateAsync(request, uid, ct), true);
    [HttpPost("qa-qc/templates/{id:int}/publish"), RequirePermission("construction.qa-qc", "template-manage"), Idempotency("construction.qa-qc.template.publish", requireKey: true)]
    public Task<IActionResult> PublishTemplate(int projectId, int id, ProcurementTransitionRequest request, CancellationToken ct)
    { request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion); return Run(projectId, uid => service.PublishTemplateAsync(id, request.RowVersion, ct)); }

    [HttpGet("qa-qc/templates/{id:int}/deletion-impact"), RequirePermission("construction.qa-qc", "template-manage")]
    public Task<IActionResult> TemplateDeletionImpact(int projectId, int id, CancellationToken ct) => Run(projectId, uid => service.GetTemplateDeletionImpactAsync(id, ct));
    [HttpDelete("qa-qc/templates/{id:int}"), RequirePermission("construction.qa-qc", "template-manage"), Idempotency("construction.qa-qc.template.delete", requireKey: true)]
    public Task<IActionResult> DeleteTemplate(int projectId, int id, ConfirmDeletionRequest request, CancellationToken ct) =>
        Run(projectId, async uid => await DeleteAsync(projectId, id, "construction.qa-qc.template.delete", EntityTypes.QaQcTemplate,
            () => service.DeleteTemplateAsync(id, request, ct)));
    [HttpGet("qa-qc/required-templates"), RequirePermission("construction.qa-qc", "view")]
    public Task<IActionResult> RequiredTemplates(int projectId, CancellationToken ct) =>
        Run(projectId, uid => service.ListRequiredTemplatesAsync(projectId, ct));
    [HttpPost("qa-qc/required-templates"), RequirePermission("construction.qa-qc", "plan"), RequirePermission("construction.qa-qc", "view"), Idempotency("construction.qa-qc.required-template.add", requireKey: true)]
    public Task<IActionResult> AddRequiredTemplates(int projectId, AddRequiredQaQcTemplatesRequest request, CancellationToken ct) =>
        Run(projectId, async uid =>
        {
            var items = await service.AddRequiredTemplatesAsync(projectId, request, uid, ct);
            LogRequiredTemplate(projectId, "add", projectId.ToString(), new { request.TemplateIds });
            return items;
        });
    [HttpPost("qa-qc/required-templates/{id:int}/remove"), RequirePermission("construction.qa-qc", "plan"), RequirePermission("construction.qa-qc", "view"), Idempotency("construction.qa-qc.required-template.remove", requireKey: true)]
    public Task<IActionResult> RemoveRequiredTemplate(int projectId, int id, ProcurementTransitionRequest request, CancellationToken ct)
    { request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion); return ChangeRequired(projectId, id, "remove", null, _ => service.RemoveRequiredTemplateAsync(projectId, id, request.RowVersion, ct)); }
    [HttpPost("qa-qc/required-templates/{id:int}/not-applicable"), RequirePermission("construction.qa-qc", "plan"), RequirePermission("construction.qa-qc", "view"), Idempotency("construction.qa-qc.required-template.not-applicable", requireKey: true)]
    public Task<IActionResult> TemplateNotApplicable(int projectId, int id, ProcurementTransitionRequest request, CancellationToken ct)
    { request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion); return ChangeRequired(projectId, id, "not-applicable", request.Reason, uid => service.RequestTemplateNotApplicableAsync(projectId, id, request, uid, ct)); }
    [HttpPost("qa-qc/required-templates/{id:int}/approve"), RequirePermission("construction.qa-qc", "plan-approve"), RequirePermission("construction.qa-qc", "view"), Idempotency("construction.qa-qc.required-template.approve", requireKey: true)]
    public Task<IActionResult> ApproveRequiredTemplate(int projectId, int id, ProcurementTransitionRequest request, CancellationToken ct)
    { request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion); return ChangeRequired(projectId, id, "approve", null, uid => service.ApproveRequiredTemplateAsync(projectId, id, request.RowVersion, uid, ct)); }
    [HttpPost("qa-qc/required-templates/{id:int}/require"), RequirePermission("construction.qa-qc", "plan-approve"), RequirePermission("construction.qa-qc", "view"), Idempotency("construction.qa-qc.required-template.require", requireKey: true)]
    public Task<IActionResult> RequireTemplateAgain(int projectId, int id, ProcurementTransitionRequest request, CancellationToken ct)
    { request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion); return ChangeRequired(projectId, id, "require", null, _ => service.RequireTemplateAgainAsync(projectId, id, request.RowVersion, ct)); }
    [HttpGet("qa-qc/dossiers"), RequirePermission("construction.qa-qc", "view")]
    public Task<IActionResult> Dossiers(int projectId, CancellationToken ct, [FromQuery] int? page = null,
        [FromQuery] int? recordId = null, [FromQuery] int? contractId = null, [FromQuery] bool archived = false) =>
        Run(projectId, async uid =>
        {
            var pagination = archived || page.HasValue || recordId.HasValue || contractId.HasValue
                ? new ConstructionProjectPage { Number = page ?? 1, Archived = archived, Id = recordId, ContractId = contractId } : null;
            var items = await service.ListDossiersAsync(projectId, ct, pagination);
            if (pagination is not null)
                Response.Headers["X-Total-Count"] = pagination.Total.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return items;
        });
    [HttpGet("qa-qc/dossiers/{id:int}"), RequirePermission("construction.qa-qc", "view")]
    public Task<IActionResult> Dossier(int projectId, int id, CancellationToken ct) => Run(projectId, uid => service.GetDossierAsync(projectId, id, ct));
    [HttpPost("qa-qc/dossiers"), RequirePermission("construction.qa-qc", "view"), Idempotency("construction.qa-qc.dossier.create", requireKey: true)]
    public Task<IActionResult> CreateDossier(int projectId, CreateQaQcDossierRequest request, CancellationToken ct) => RunManage(projectId, "construction.qa-qc", (uid, _) => service.CreateDossierAsync(projectId, request, uid, ct), true);
    [HttpPut("qa-qc/dossiers/{id:int}"), RequirePermission("construction.qa-qc", "view"), Idempotency("construction.qa-qc.dossier.update", requireKey: true)]
    public Task<IActionResult> UpdateDossier(int projectId, int id, CreateQaQcDossierRequest request, CancellationToken ct)
    { request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion); return RunManage(projectId, "construction.qa-qc", (uid, supervisor) => service.UpdateDossierAsync(projectId, id, request, request.RowVersion, uid, ct, supervisor)); }
    [HttpPost("qa-qc/dossiers/{id:int}/submit"), RequirePermission("construction.qa-qc", "view"), Idempotency("construction.qa-qc.dossier.submit", requireKey: true)]
    public Task<IActionResult> SubmitDossier(int projectId, int id, ProcurementTransitionRequest request, CancellationToken ct)
    { request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion); return RunManage(projectId, "construction.qa-qc", (uid, supervisor) => acceptance.SubmitAsync(projectId, id, request.RowVersion!, uid, supervisor, ct)); }

    [HttpPost("qa-qc/dossiers/{id:int}/archive"), RequirePermission("construction.qa-qc", "archive"), RequirePermission("construction.qa-qc", "view")]
    public Task<IActionResult> ArchiveQaQcDossier(int projectId, int id, ArchiveRecordRequest request, CancellationToken ct) =>
        Run(projectId, async uid => await archive.ArchiveAsync<QaQcDossier>(projectId, id, uid, request.Reason, ct) ? new { id } : null);

    [HttpPost("qa-qc/dossiers/{id:int}/restore"), RequirePermission("construction.qa-qc", "restore"), RequirePermission("construction.qa-qc", "view")]
    public Task<IActionResult> RestoreQaQcDossier(int projectId, int id, CancellationToken ct) =>
        Run(projectId, async uid => await archive.RestoreAsync<QaQcDossier>(projectId, id, uid, ct) ? new { id } : null);

    [HttpGet("qa-qc/dossiers/{id:int}/deletion-impact"), RequirePermission("construction.qa-qc", "purge"), RequirePermission("construction.qa-qc", "view")]
    public Task<IActionResult> QaQcDossierImpact(int projectId, int id, CancellationToken ct) =>
        Run(projectId, _ => archive.ImpactAsync<QaQcDossier>(projectId, id, ct));

    [HttpDelete("qa-qc/dossiers/{id:int}"), RequirePermission("construction.qa-qc", "purge"), RequirePermission("construction.qa-qc", "view")]
    public Task<IActionResult> PurgeQaQcDossier(int projectId, int id, ConfirmDeletionRequest request, CancellationToken ct) =>
        Run(projectId, async uid => await archive.PurgeAsync<QaQcDossier>(projectId, id, uid, request, ct) ? new { id } : null);
    [HttpPost("qa-qc/dossiers/{id:int}/cm-decision"), RequirePermission("construction.qa-qc", "cm-review"), Idempotency("construction.qa-qc.dossier.cm-decision", requireKey: true)]
    public Task<IActionResult> DecideDossier(int projectId, int id, CmDecisionRequest request, CancellationToken ct)
    { request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion); return Run(projectId, uid => acceptance.CmDecideAsync(projectId, id, request, uid, ct)); }
    [HttpPost("qa-qc/dossiers/{id:int}/site-check"), RequirePermission("construction.qa-qc", "site-check"), Idempotency("construction.qa-qc.dossier.site-check", requireKey: true)]
    public Task<IActionResult> SiteCheckDossier(int projectId, int id, QaQcSiteCheckRequest request, CancellationToken ct)
    { request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion); return Run(projectId, uid => acceptance.SiteCheckAsync(projectId, id, request, uid, ct)); }
    [HttpPost("qa-qc/dossiers/{id:int}/owner-invite"), RequirePermission("construction.qa-qc", "site-check"), Idempotency("construction.qa-qc.dossier.owner-invite", requireKey: true)]
    public Task<IActionResult> InviteOwner(int projectId, int id, QaQcOwnerInviteRequest request, CancellationToken ct)
    { request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion); return Run(projectId, uid => acceptance.InviteOwnerAsync(projectId, id, request, uid, ct)); }
    [HttpPost("qa-qc/dossiers/{id:int}/owner-result"), RequirePermission("construction.qa-qc", "site-check"), Idempotency("construction.qa-qc.dossier.owner-result", requireKey: true)]
    public Task<IActionResult> RecordOwnerResult(int projectId, int id, QaQcOwnerResultRequest request, CancellationToken ct)
    { request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion); return Run(projectId, uid => acceptance.RecordOwnerResultAsync(projectId, id, request, uid, ct)); }

    [HttpGet("qs-batches"), RequirePermission("construction.qs", "view")]
    public Task<IActionResult> Qs(int projectId, CancellationToken ct, [FromQuery] int? page = null,
        [FromQuery] int? recordId = null, [FromQuery] int? contractId = null,
        [FromQuery] ConstructionQsDirection? predecessorDirection = null, [FromQuery] string? search = null, [FromQuery] bool archived = false) =>
        Run(projectId, async uid =>
        {
            var pagination = archived || page.HasValue || recordId.HasValue || contractId.HasValue || predecessorDirection.HasValue
                ? new ConstructionProjectPage
                {
                    Number = page ?? 1,
                    Archived = archived,
                    Id = recordId,
                    ContractId = contractId,
                    PredecessorDirection = predecessorDirection,
                    Search = search,
                }
                : null;
            var items = await service.ListQsAsync(projectId, ct, pagination, uid);
            if (pagination is not null)
                Response.Headers["X-Total-Count"] = pagination.Total.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return items;
        }, authorize: uid => access.CanViewQsBatchAsync(uid, projectId, recordId, ct));
    [HttpGet("boq-comparison"), RequirePermission("construction.qs", "view")]
    public Task<IActionResult> BoqComparison(int projectId, CancellationToken ct,
        [FromQuery] int? contractId = null, [FromQuery] string? month = null) =>
        Run(projectId, async uid => await boqComparison.GetAsync(projectId, contractId, month,
            await permissions.HasAsync(uid, "proc.boq.view", ct), ct));

    [HttpGet("quantity-plan"), RequirePermission("construction.qs", "view")]
    public Task<IActionResult> QuantityPlan(int projectId, CancellationToken ct,
        [FromQuery] int? contractId = null, [FromQuery] int? versionId = null) =>
        Run(projectId, uid => plans.GetAsync(projectId, contractId, versionId, uid, ct));

    [HttpPut("quantity-plan"), RequirePermission("construction.qs", "view"), RequirePermission("construction.qs", "plan.manage")]
    [Idempotency("construction.qs.plan.save", typeof(RfqIdempotencyGuard), requireKey: true)]
    public Task<IActionResult> SaveQuantityPlan(int projectId, SaveQuantityPlanRequest request, CancellationToken ct) =>
        PlanWrite(projectId, "save", uid =>
        {
            request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion);
            return plans.SaveDraftAsync(projectId, request, uid, ct);
        });

    [HttpGet("quantity-plan/{id:int}/email-preview"), RequirePermission("construction.qs", "view"), RequirePermission("construction.qs", "plan.manage")]
    public Task<IActionResult> QuantityPlanEmailPreview(int projectId, int id, CancellationToken ct) =>
        Run(projectId, uid => plans.PreviewEmailAsync(projectId, id, uid, ct));

    [HttpPost("quantity-plan/{id:int}/submit"), RequirePermission("construction.qs", "view"), RequirePermission("construction.qs", "plan.manage")]
    [Idempotency("construction.qs.plan.submit", typeof(RfqIdempotencyGuard), requireKey: true)]
    public Task<IActionResult> SubmitQuantityPlan(int projectId, int id, SubmitQuantityPlanRequest request, CancellationToken ct) =>
        PlanWrite(projectId, "submit", uid => plans.SubmitAsync(projectId, id,
            CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion), request.Reason, request.PreviewToken, uid, ct));

    [HttpPost("quantity-plan/{id:int}/withdraw"), RequirePermission("construction.qs", "view"), RequirePermission("construction.qs", "plan.manage")]
    [Idempotency("construction.qs.plan.withdraw", typeof(RfqIdempotencyGuard), requireKey: true)]
    public Task<IActionResult> WithdrawQuantityPlan(int projectId, int id, ConcurrencyRequest request, CancellationToken ct) =>
        PlanWrite(projectId, "withdraw", uid => plans.WithdrawAsync(projectId, id,
            CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion), uid, ct));

    [HttpPost("quantity-plan/{id:int}/discard"), RequirePermission("construction.qs", "view"), RequirePermission("construction.qs", "plan.manage")]
    [Idempotency("construction.qs.plan.discard", typeof(RfqIdempotencyGuard), requireKey: true)]
    public Task<IActionResult> DiscardQuantityPlan(int projectId, int id, ConcurrencyRequest request, CancellationToken ct) =>
        PlanWrite(projectId, "discard", uid => plans.DiscardAsync(projectId, id,
            CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion), uid, ct));

    [HttpPost("quantity-plan/{id:int}/decision"), RequirePermission("construction.qs", "view"), RequirePermission("construction.qs", "plan.approve")]
    [DelegableDecision(PendingApprovalSources.QuantityPlan), Idempotency("construction.qs.plan.decision", requireKey: true)]
    public Task<IActionResult> DecideQuantityPlan(int projectId, int id, QuantityPlanDecisionRequest request, CancellationToken ct) =>
        PlanWrite(projectId, "decision", caller =>
        {
            request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
            return delegations.DecideAsync(caller, PendingApprovalSources.QuantityPlan, id, ApprovalDelegationActions.Of(request.Approve),
                actor => plans.DecideAsync(projectId, id, request, actor, caller, ct), ct);
        }, request.Approve);

    private Task<IActionResult> PlanWrite(int projectId, string action,
        Func<int, Task<QuantityPlanVersionResponse?>> write, bool? approved = null) =>
        Run(projectId, async uid =>
        {
            var plan = await write(uid);
            if (plan != null)
                audit.Log(new AuditEvent
                {
                    Action = $"construction.qs.plan.{action}",
                    ResourceType = EntityTypes.ConstructionQuantityPlan,
                    ResourceId = plan.Id.ToString(),
                    Message = $"Quantity plan v{plan.Version} {action} in project #{projectId}.",
                    Metadata = new { projectId, version = plan.Version, reason = plan.Reason, note = plan.DecisionNote, approved },
                });
            return plan;
        });

    [HttpGet("qs-references"), RequirePermission("construction.qs", "view")]
    public Task<IActionResult> QsReferences(int projectId, CancellationToken ct) =>
        Run(projectId, uid => service.GetQsReferencesAsync(projectId, ct));
    [HttpGet("qs-batches/{id:int}"), RequirePermission("construction.qs", "view")]
    public Task<IActionResult> Qs(int projectId, int id, CancellationToken ct) =>
        Run(projectId, uid => service.GetQsAsync(projectId, id, ct, uid),
            authorize: uid => access.CanViewQsBatchAsync(uid, projectId, id, ct));
    [HttpPost("qs-batches"), RequirePermission("construction.qs", "view"), RequirePermission("construction.qs", "create")]
    [Idempotency("construction.qs.create", requireKey: true)]
    public Task<IActionResult> CreateQs(int projectId, CreateConstructionQsBatchRequest request, CancellationToken ct) =>
        Run(projectId, uid => service.CreateQsAsync(projectId, request, uid, ct), created: true);
    [HttpPut("qs-batches/{id:int}"), RequirePermission("construction.qs", "view"), RequirePermission("construction.qs", "create"), Idempotency("construction.qs.update", requireKey: true)]
    public Task<IActionResult> UpdateQs(int projectId, int id, CreateConstructionQsBatchRequest request, CancellationToken ct)
    { request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion); return Run(projectId, uid => service.UpdateQsAsync(projectId, id, request, request.RowVersion, uid, ct)); }
    [HttpGet("qs-batches/{id:int}/approval-candidates"), RequirePermission("construction.qs", "view"), RequirePermission("construction.qs", "create")]
    public Task<IActionResult> QsApprovalCandidates(int projectId, int id, CancellationToken ct) =>
        Run(projectId, uid => service.QsApprovalCandidatesAsync(projectId, id, uid, ct));

    [HttpPost("qs-batches/{id:int}/submit"), RequirePermission("construction.qs", "view"), RequirePermission("construction.qs", "create")]
    [Idempotency("construction.qs.submit", requireKey: true)]
    public Task<IActionResult> SubmitQs(int projectId, int id, SubmitConstructionQsRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.SubmitQsAsync(projectId, id, request, uid, ct));
    }

    [HttpPost("qs-batches/{id:int}/withdraw"), RequirePermission("construction.qs", "view")]
    [Idempotency("construction.qs.withdraw", requireKey: true)]
    public Task<IActionResult> WithdrawQs(int projectId, int id, QsReasonRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.WithdrawQsAsync(projectId, id, request, uid, ct));
    }

    [HttpPost("qs-batches/{id:int}/take-over"), RequirePermission("construction.qs", "view"), RequirePermission("construction.qs", "create")]
    [Idempotency("construction.qs.take-over", requireKey: true)]
    public Task<IActionResult> TakeOverQs(int projectId, int id, QsReasonRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.TakeOverQsAsync(projectId, id, request, uid, ct));
    }

    [HttpPost("qs-batches/{id:int}/archive"), RequirePermission("construction.qs", "archive"), RequirePermission("construction.qs", "view")]
    public Task<IActionResult> ArchiveConstructionQsBatch(int projectId, int id, ArchiveRecordRequest request, CancellationToken ct) =>
        Run(projectId, async uid => await archive.ArchiveAsync<ConstructionQsBatch>(projectId, id, uid, request.Reason, ct) ? new { id } : null);

    [HttpPost("qs-batches/{id:int}/restore"), RequirePermission("construction.qs", "restore"), RequirePermission("construction.qs", "view")]
    public Task<IActionResult> RestoreConstructionQsBatch(int projectId, int id, CancellationToken ct) =>
        Run(projectId, async uid => await archive.RestoreAsync<ConstructionQsBatch>(projectId, id, uid, ct) ? new { id } : null);

    [HttpGet("qs-batches/{id:int}/deletion-impact"), RequirePermission("construction.qs", "purge"), RequirePermission("construction.qs", "view")]
    public Task<IActionResult> ConstructionQsBatchImpact(int projectId, int id, CancellationToken ct) =>
        Run(projectId, _ => archive.ImpactAsync<ConstructionQsBatch>(projectId, id, ct));

    [HttpDelete("qs-batches/{id:int}"), RequirePermission("construction.qs", "purge"), RequirePermission("construction.qs", "view")]
    public Task<IActionResult> PurgeConstructionQsBatch(int projectId, int id, ConfirmDeletionRequest request, CancellationToken ct) =>
        Run(projectId, async uid => await archive.PurgeAsync<ConstructionQsBatch>(projectId, id, uid, request, ct) ? new { id } : null);
    [HttpPost("qs-batches/{id:int}/cm-decision"), RequirePermission("construction.qs", "view"), RequirePermission("construction.qs", "cm-review")]
    [DelegableDecision(PendingApprovalSources.QsBatch), Idempotency("construction.qs.cm-decision", requireKey: true)]
    public Task<IActionResult> DecideQs(int projectId, int id, CmDecisionRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => delegations.DecideAsync(uid, PendingApprovalSources.QsBatch, id,
            ApprovalDelegationActions.Of(request.Approved),
            actor => service.DecideQsAsync(projectId, id, request, actor, ct, callerUserId: uid), ct),
            authorize: uid => access.CanViewQsBatchAsync(uid, projectId, id, ct));
    }

    [HttpPost("qs-batches/{id:int}/pm-decision"), RequirePermission("construction.qs", "view"), RequirePermission("construction.qs", "approve")]
    [DelegableDecision(PendingApprovalSources.QsBatch), Idempotency("construction.qs.pm-decision", requireKey: true)]
    public Task<IActionResult> DecideQsAsPm(int projectId, int id, CmDecisionRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => delegations.DecideAsync(uid, PendingApprovalSources.QsBatch, id,
            ApprovalDelegationActions.Of(request.Approved),
            actor => service.DecideQsAsync(projectId, id, request, actor, ct, pm: true, callerUserId: uid), ct),
            authorize: uid => access.CanViewQsBatchAsync(uid, projectId, id, ct));
    }

    [HttpPost("qs-batches/{id:int}/owner-dispatch"), RequirePermission("construction.qs", "view"), RequirePermission("construction.qs", "owner-dispatch")]
    [Idempotency("construction.qs.owner-dispatch", requireKey: true)]
    public Task<IActionResult> RecordQsOwnerDispatch(int projectId, int id, QsOwnerDispatchRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.RecordQsOwnerDispatchAsync(projectId, id, request, uid, ct));
    }

    private async Task<IActionResult> Run<T>(int projectId, Func<int, Task<T>> action, bool created = false,
        Func<int, Task<bool>>? authorize = null)
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"); if (!int.TryParse(raw, out var userId)) return Unauthorized();
        var canAccess = authorize is null
            ? await access.CanViewOperationalProjectAsync(userId, projectId, HttpContext.RequestAborted)
            : await authorize(userId);
        if (!canAccess) return NotFound();
        try { var value = await action(userId); if (value is null) return NotFound(); return created ? StatusCode(StatusCodes.Status201Created, value) : Ok(value); }
        catch (ContractValidationException ex) when (ApprovalEmailErrors.BodyOf(ex) is { } body) { return BadRequest(body); }
        catch (ConstructionOperationException ex) { return BadRequest(new { code = ex.Code, message = ex.Message, @params = ex.Values }); }
        catch (ProcurementOperationException ex) { return BadRequest(new { code = ex.Code, message = ex.Message, @params = ex.Values }); }
        catch (QaQcAcceptanceException ex) { return BadRequest(new { code = ex.Code, field = ex.Field, message = ex.Message }); }
        catch (DeletionPlanChangedException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex) when (SqlErrors.IsDeadlock(ex)) { return Conflict(new { code = SqlErrors.RetryCode, message = SqlErrors.RetryMessage }); }
    }

    private async Task<IActionResult> RunOptional<T>(int projectId, Func<int, Task<T?>> action)
        where T : class
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        if (!int.TryParse(raw, out var userId)) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId, projectId, HttpContext.RequestAborted))
            return NotFound();
        try
        {
            var value = await action(userId);
            return value is null ? NoContent() : Ok(value);
        }
        catch (ConstructionOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>
    /// Allows BCH authors (<c>module.create</c>) and CM supervisors
    /// (<c>module.cm-review</c>). The permission filter ANDs multiple
    /// attributes, so the OR is enforced here instead of with a second
    /// <see cref="RequirePermissionAttribute"/>.
    /// </summary>
    private async Task<IActionResult> RunManage<T>(int projectId, string module, Func<int, bool, Task<T>> action, bool created = false)
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"); if (!int.TryParse(raw, out var userId)) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId, projectId, HttpContext.RequestAborted)) return NotFound();
        var ct = HttpContext.RequestAborted;
        var supervisor = await permissions.HasAsync(userId, $"{module}.cm-review", ct);
        if (!supervisor && !await permissions.HasAsync(userId, $"{module}.create", ct)) return Forbid();
        try { var value = await action(userId, supervisor); if (value is null) return NotFound(); return created ? StatusCode(StatusCodes.Status201Created, value) : Ok(value); }
        catch (ConstructionOperationException ex) { return BadRequest(new { code = ex.Code, message = ex.Message, @params = ex.Values }); }
        catch (ProcurementOperationException ex) { return BadRequest(new { code = ex.Code, message = ex.Message, @params = ex.Values }); }
        catch (QaQcAcceptanceException ex) { return BadRequest(new { code = ex.Code, field = ex.Field, message = ex.Message }); }
        catch (DeletionPlanChangedException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex) when (SqlErrors.IsDeadlock(ex)) { return Conflict(new { code = SqlErrors.RetryCode, message = SqlErrors.RetryMessage }); }
    }

    private Task<IActionResult> ChangeRequired(int projectId, int id, string action, string? reason, Func<int, Task<string?>> change) =>
        Run(projectId, async uid =>
        {
            if (await change(uid) is not { } code) return null;
            LogRequiredTemplate(projectId, action, id.ToString(), new { TemplateCode = code, Reason = reason?.Trim() });
            return (object?)new { id };
        });
    // The row holds the current state only; the log keeps who did what, and the reasons later cleared.
    // The reason goes into NewValue: a message is cut at 500 characters.
    private void LogRequiredTemplate(int projectId, string action, string id, object value) => audit.Log(new AuditEvent
    {
        Action = $"construction.qa-qc.required-template.{action}",
        ResourceType = nameof(ProjectRequiredQaQcTemplate),
        ResourceId = id,
        Message = $"Required template {action} in operational project #{projectId}.",
        NewValue = value,
    });
    private async Task<object?> DeleteAsync(int projectId, int id, string action, string resourceType, Func<Task<bool>> operation)
    {
        if (!await operation()) return null;
        audit.Log(new AuditEvent
        {
            Action = action,
            ResourceType = resourceType,
            ResourceId = id.ToString(),
            Message = $"{resourceType} #{id} deleted in operational project #{projectId}.",
        });
        return new { id };
    }
}
