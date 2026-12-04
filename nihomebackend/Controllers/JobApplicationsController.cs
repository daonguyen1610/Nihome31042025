using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

[ApiController]
[Route("api/job-applications")]
[Route("api/v1/job-applications")]
public class JobApplicationsController(JobApplicationService svc) : ControllerBase
{
    /// <summary>Admin: list all applications, optionally filter by position or status.</summary>
    [HttpGet]
    [Authorize]
    [RequirePermission("recruitment.applications", "view")]
    public async Task<IActionResult> GetAll([FromQuery] int? positionId, [FromQuery] string? status)
        => Ok(await svc.GetAllAsync(positionId, status));

    /// <summary>Admin: open the applicant's CV.</summary>
    [HttpGet("{id:int}/cv")]
    [Authorize]
    [RequirePermission("recruitment.applications", "view")]
    public async Task<IActionResult> GetCv(
        int id,
        [FromServices] IBusinessDocumentStorageService storage,
        [FromServices] IWebHostEnvironment env,
        CancellationToken ct)
    {
        var fileName = Path.GetFileName(await svc.GetCvUrlAsync(id, ct));
        if (string.IsNullOrEmpty(fileName)) return NotFound();
        var content = storage.GetContent(BusinessDocumentArea.JobApplications, fileName);
        if (content != null) return PhysicalFile(content.FullPath, content.ContentType);

        // CVs sent before they moved to the private folder. Octet-stream keeps an old SVG from running.
        var oldPath = Path.Combine(env.ContentRootPath, "wwwroot", "files", "cv", fileName);
        return System.IO.File.Exists(oldPath) ? PhysicalFile(oldPath, "application/octet-stream") : NotFound();
    }

    /// <summary>Public: submit a job application.</summary>
    [HttpPost]
    public async Task<IActionResult> Submit([FromBody] SubmitJobApplicationRequest req)
    {
        try
        {
            var created = await svc.SubmitAsync(req);
            return StatusCode(201, created);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Admin: update application status.</summary>
    [HttpPatch("{id:int}/status")]
    [Authorize]
    [RequirePermission("recruitment.applications", "manage")]
    public async Task<IActionResult> UpdateStatus(int id, [FromBody] UpdateApplicationStatusRequest req)
    {
        try
        {
            var updated = await svc.UpdateStatusAsync(id, req.Status);
            return updated == null ? NotFound() : Ok(updated);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Admin: delete an application.</summary>
    [HttpDelete("{id:int}")]
    [Authorize]
    [RequirePermission("recruitment.applications", "manage")]
    public async Task<IActionResult> Delete(int id)
        => await svc.DeleteAsync(id) ? NoContent() : NotFound();
}
