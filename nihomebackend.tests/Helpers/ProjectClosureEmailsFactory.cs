using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Services;

namespace nihomebackend.tests.Helpers;

/// <summary>Builds the gate 6 and 7 email notifier for a unit test: a real queue service, a known site address and no mail server.</summary>
public static class ProjectClosureEmailsFactory
{
    public static ProjectClosureEmails Create(AppDbContext db)
    {
        var request = new DefaultHttpContext();
        request.Request.Scheme = "https";
        request.Request.Host = new HostString("nihome.test");
        return new ProjectClosureEmails(
            new ApprovalEmailService(db, Mock.Of<IEmailService>(), Mock.Of<INotificationService>(),
                NullLogger<ApprovalEmailService>.Instance),
            new HttpContextAccessor { HttpContext = request },
            NullLogger<ProjectClosureEmails>.Instance);
    }
}
