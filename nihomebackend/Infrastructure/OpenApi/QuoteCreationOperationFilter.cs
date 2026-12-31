using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.OpenApi.Models;
using NihomeBackend.Controllers;
using NihomeBackend.Models.DTOs.Requests;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace NihomeBackend.Infrastructure.OpenApi;

public sealed class QuoteCreationOperationFilter : IOperationFilter
{
    public static ApiDescription ResolveConflict(IEnumerable<ApiDescription> descriptions)
    {
        var actions = descriptions.ToList();
        if (actions.Count == 2 && actions.All(action =>
                action.ActionDescriptor is ControllerActionDescriptor descriptor &&
                descriptor.ControllerTypeInfo.AsType() == typeof(QuotesController) &&
                descriptor.MethodInfo.Name is nameof(QuotesController.Create) or nameof(QuotesController.CreateFile)))
        {
            return actions.Single(action => ((ControllerActionDescriptor)action.ActionDescriptor).MethodInfo.Name
                == nameof(QuotesController.Create));
        }

        throw new SwaggerGeneratorException("Conflicting actions for " + actions[0].RelativePath);
    }

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (context.MethodInfo.DeclaringType != typeof(QuotesController) ||
            context.MethodInfo.Name != nameof(QuotesController.Create) || operation.RequestBody is null)
            return;

        operation.RequestBody.Content["multipart/form-data"] = new OpenApiMediaType
        {
            Schema = new OpenApiSchema
            {
                AllOf = [context.SchemaGenerator.GenerateSchema(typeof(CreateFileQuoteRequest), context.SchemaRepository)],
                Required = new HashSet<string> { "customerId", "file" },
            },
        };
        var idempotency = operation.Parameters.Single(parameter => parameter.Name == "Idempotency-Key");
        idempotency.Description = "Required for multipart/form-data. Optional for application/json.";
    }
}
