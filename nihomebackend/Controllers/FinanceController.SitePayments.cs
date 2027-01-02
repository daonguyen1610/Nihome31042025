using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Constants;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

public sealed partial class FinanceController
{
    private const string SitePayments = "/api/operational-projects/{projectId:int}/finance/payment-requests";
    private const string VersionedSitePayments = "/api/v1/operational-projects/{projectId:int}/finance/payment-requests";

    [HttpGet("site-payment-projects")]
    [RequirePermission("finance.payments", "view", AlternativeCode = FinanceService.SiteRequestPermission)]
    public async Task<ActionResult<IReadOnlyList<SitePaymentProjectOption>>> SitePaymentProjects(CancellationToken ct)
    {
        if (GetUserId() is not int userId) return Unauthorized();
        return Ok(await service.ListSitePaymentProjectsAsync(userId, ct));
    }

    [HttpGet(SitePayments)]
    [HttpGet(VersionedSitePayments)]
    [RequirePermission("finance.payments", "view", AlternativeCode = FinanceService.SiteRequestPermission)]
    public async Task<ActionResult<IReadOnlyList<PaymentRequestResponse>>> ListSitePayments(int projectId, CancellationToken ct)
    {
        if (GetUserId() is not int userId) return Unauthorized();
        var result = await service.ListSitePaymentsAsync(projectId, userId, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet(SitePayments + "/references")]
    [HttpGet(VersionedSitePayments + "/references")]
    [RequirePermission("finance.payments", "request")]
    public async Task<ActionResult<PaymentReferencesResponse>> SitePaymentReferences(int projectId, CancellationToken ct)
    {
        if (GetUserId() is not int userId) return Unauthorized();
        var result = await service.GetSitePaymentReferencesAsync(projectId, userId, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet(SitePayments + "/{id:int}")]
    [HttpGet(VersionedSitePayments + "/{id:int}")]
    [RequirePermission("finance.payments", "view", AlternativeCode = FinanceService.SiteRequestPermission)]
    public async Task<ActionResult<PaymentRequestResponse>> SitePayment(int projectId, int id, CancellationToken ct)
    {
        if (GetUserId() is not int userId) return Unauthorized();
        var result = await service.GetSitePaymentAsync(projectId, id, userId, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost(SitePayments)]
    [HttpPost(VersionedSitePayments)]
    [RequirePermission("finance.payments", "request")]
    [Idempotency("finance.site-payment.create", requireKey: true)]
    public Task<ActionResult<PaymentRequestResponse>> CreateSitePayment(int projectId, PaymentRequestUpsertRequest request, CancellationToken ct) =>
        ExecuteNullable(null, EntityTypes.PaymentRequest, "finance.payment.create",
            userId => service.CreateSitePaymentAsync(projectId, request, userId, ct), created: true);

    [HttpPut(SitePayments + "/{id:int}")]
    [HttpPut(VersionedSitePayments + "/{id:int}")]
    [RequirePermission("finance.payments", "request")]
    [Idempotency("finance.site-payment.update", requireKey: true)]
    public Task<ActionResult<PaymentRequestResponse>> UpdateSitePayment(int projectId, int id, PaymentRequestUpsertRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return ExecuteNullable(id, EntityTypes.PaymentRequest, "finance.payment.update",
            userId => service.UpdateSitePaymentAsync(projectId, id, request, userId, ct));
    }

    [HttpPost(SitePayments + "/{id:int}/submit")]
    [HttpPost(VersionedSitePayments + "/{id:int}/submit")]
    [RequirePermission("finance.payments", "request")]
    [Idempotency("finance.site-payment.submit", requireKey: true)]
    public Task<ActionResult<PaymentRequestResponse>> SubmitSitePayment(int projectId, int id, FinanceTransitionRequest request, CancellationToken ct) =>
        PaymentTransition(id, request, "submit", userId => service.SubmitSitePaymentAsync(projectId, id, request, userId, ct));

    [HttpPost(SitePayments + "/{id:int}/attachments")]
    [HttpPost(VersionedSitePayments + "/{id:int}/attachments")]
    [RequirePermission("finance.payments", "request")]
    [RequestSizeLimit(ProjectDocumentStorageService.MultipartBodyLengthLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = ProjectDocumentStorageService.MultipartBodyLengthLimit)]
    public Task<ActionResult<PaymentRequestResponse>> UploadSitePaymentAttachment(
        int projectId, int id, [FromForm] PaymentAttachmentUploadRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return ExecuteNullable(id, EntityTypes.PaymentRequest, "finance.payment.attachment.upload",
            userId => service.UploadSitePaymentAttachmentAsync(projectId, id, request, userId, ct));
    }

    [HttpDelete(SitePayments + "/{id:int}/attachments/{attachmentId:int}")]
    [HttpDelete(VersionedSitePayments + "/{id:int}/attachments/{attachmentId:int}")]
    [RequirePermission("finance.payments", "request")]
    public Task<ActionResult<PaymentRequestResponse>> RemoveSitePaymentAttachment(int projectId, int id, int attachmentId, CancellationToken ct)
    {
        var token = CrmConcurrency.ResolveRequiredRequestToken(Request, null);
        return ExecuteNullable(id, EntityTypes.PaymentRequest, "finance.payment.attachment.remove",
            userId => service.RemoveSitePaymentAttachmentAsync(projectId, id, attachmentId, token, userId, ct));
    }

    [HttpGet("payment-requests/{id:int}/attachments/{attachmentId:int}/content")]
    public async Task<IActionResult> PaymentAttachmentContent(int id, int attachmentId, int? revisionNumber, CancellationToken ct)
    {
        if (GetUserId() is not int userId) return Unauthorized();
        try
        {
            var file = await service.DownloadPaymentAttachmentAsync(id, attachmentId, revisionNumber, userId, ct);
            if (file is null) return NotFound();
            Response.ContentType = file.ContentType;
            Response.Headers["Cache-Control"] = "private, no-store";
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            var disposition = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue("attachment");
            disposition.SetHttpFileName(file.OriginalFileName);
            Response.Headers["Content-Disposition"] = disposition.ToString();
            await file.WriteToAsync(Response.Body, ct);
            return new EmptyResult();
        }
        catch (ProjectDocumentFileMissingException exception)
        {
            return Conflict(new { code = "DRIVE_FILE_MISSING", message = exception.Message });
        }
    }
}
