using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

public static class DesignRecordCancellationResults
{
    /// <summary>The refusal as the client reads it: a stable code, the message, and the right status.</summary>
    public static ObjectResult Refused(this ControllerBase controller, DesignRecordCancellationException exception) =>
        controller.StatusCode(exception.Code switch
        {
            DesignRecordCancellation.NotAllowed => StatusCodes.Status403Forbidden,
            DesignRecordCancellation.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest,
        }, new { code = exception.Code, message = exception.Message });
}
