using NihomeBackend.Data;
using NihomeBackend.Extensions;
using NihomeBackend.Infrastructure;
using NihomeBackend.Infrastructure.Logging;
using NihomeBackend.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using System.Globalization;

// IIS takes the culture of its Windows host (vi-VN writes "1.000"). Server text always uses a
// comma between thousands and a dot for decimals.
CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;

var currentDirectory = Directory.GetCurrentDirectory();

var configuredFrontendDistPath = Environment.GetEnvironmentVariable("NIHOMEWEB_DIST_PATH");
string? frontendDistPath = null;

if (!string.IsNullOrWhiteSpace(configuredFrontendDistPath))
{
    var resolvedConfiguredFrontendDistPath = Path.IsPathRooted(configuredFrontendDistPath)
        ? configuredFrontendDistPath
        : Path.GetFullPath(Path.Combine(currentDirectory, configuredFrontendDistPath));

    if (!Directory.Exists(resolvedConfiguredFrontendDistPath))
    {
        throw new InvalidOperationException(
            $"NIHOMEWEB_DIST_PATH points to a non-existent directory: {resolvedConfiguredFrontendDistPath}");
    }

    frontendDistPath = resolvedConfiguredFrontendDistPath;
}
else
{
    var localFrontendDistPath = Path.GetFullPath(
        Path.Combine(currentDirectory, "..", "nihomeweb", "dist"));
    const string dockerFrontendDistPath = "/nihomeweb/dist";

    if (Directory.Exists(localFrontendDistPath))
    {
        frontendDistPath = localFrontendDistPath;
    }
    else if (Directory.Exists(dockerFrontendDistPath))
    {
        frontendDistPath = dockerFrontendDistPath;
    }
}

var appOptions = new WebApplicationOptions
{
    Args = args,
    ContentRootPath = currentDirectory,
    WebRootPath = !string.IsNullOrWhiteSpace(frontendDistPath)
        ? frontendDistPath
        : null
};

var builder = WebApplication.CreateBuilder(appOptions);

builder.Logging.ClearProviders();
builder.Logging.AddConfiguration(builder.Configuration.GetSection("Logging"));
builder.Services.Configure<NiconJsonConsoleFormatterOptions>(
    builder.Configuration.GetSection("Logging:Json"));
builder.Logging
    .AddConsole(options => options.FormatterName = NiconJsonConsoleFormatter.FormatterName)
    .AddConsoleFormatter<NiconJsonConsoleFormatter, NiconJsonConsoleFormatterOptions>();

builder.Services.AddOpenApiServices();
builder.Services.AddFrontendCors(builder.Configuration);
builder.Services.AddAuthAndEmail(builder.Configuration);
builder.Services.AddScoped<TimeService>();

// Central exception handling: every uncaught exception flows through
// GlobalExceptionHandler which writes a ProblemDetails body and logs with
// the request's TraceIdentifier so an incident can be traced back to a
// single log line.
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

var app = builder.Build();

// UseExceptionHandler must run before any middleware that may throw, so the
// handler can catch failures from auth, MVC, static files, etc.
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseDefaultFiles();
app.Use(async (context, next) =>
{
    var path = PrivateFiles.Normalize(context.Request.Path.Value ?? "/");
    // Applicants' CVs from before they moved to a private folder share /files/cv with public brochures.
    if (PrivateFiles.IsPrivate(context.Request.Path.Value ?? "/") ||
        (path.StartsWith("/files/cv/", StringComparison.OrdinalIgnoreCase) &&
         await context.RequestServices.GetRequiredService<AppDbContext>().JobApplications
             .AnyAsync(application => application.CvUrl == path, context.RequestAborted)))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    await next();
});
var spaFiles = new StaticFileOptions { OnPrepareResponse = SpaHosting.ApplyCacheHeaders };
app.UseWhen(context => !context.Request.Path.StartsWithSegments(ProjectDocumentStorageService.ManagedPrefix),
    branch => branch.UseStaticFiles(spaFiles));

var uploadImagesPath = Path.Combine(builder.Environment.ContentRootPath, "wwwroot", "images", "upload");
Directory.CreateDirectory(uploadImagesPath);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uploadImagesPath),
    RequestPath = "/images/upload"
});

var uploadCvPath = Path.Combine(builder.Environment.ContentRootPath, "wwwroot", "files", "cv");
Directory.CreateDirectory(uploadCvPath);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uploadCvPath),
    RequestPath = "/files/cv"
});

app.UseRouting();
app.UseMiddleware<RequestLoggingMiddleware>();
app.UseCors(FrontendCorsExtensions.PolicyName);
app.UseAuthentication();
app.UseAuthorization();

// In integration tests the WebApplicationFactory provisions and seeds the database itself,
// so we skip the production migrate/seed path that targets SQL Server.
if (!string.Equals(app.Environment.EnvironmentName, "IntegrationTests", StringComparison.OrdinalIgnoreCase))
{
    app.MigrateDatabase();
}

app.MapControllers();

app.MapFallbackToFile($"{{*path:regex({SpaHosting.FallbackPathRegex})}}", "index.html", spaFiles);

app.Lifetime.ApplicationStarted.Register(() => _ = Task.Run(() =>
{
    try
    {
        ProjectBoqTemplateCatalog.WarmUp();
    }
    catch (Exception exception)
    {
        app.Logger.LogWarning(exception, "BOQ template warm-up failed; the first request will read the templates instead.");
    }
}));

app.Run();

public partial class Program { }
