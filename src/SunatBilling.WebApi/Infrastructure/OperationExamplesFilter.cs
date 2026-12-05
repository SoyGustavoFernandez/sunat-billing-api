using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using SunatBilling.Application.Features.Tenants;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace SunatBilling.WebApi.Infrastructure;

// Adds request, response and error examples, and the closed list of print formats
public sealed class OperationExamplesFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var body = context.ApiDescription.ParameterDescriptions.FirstOrDefault(p => p.Source?.Id == "Body")?.Type;
        if (body is not null && ApiExamples.Requests.TryGetValue(body, out var request))
        {
            SetExample(operation.RequestBody?.Content, "application/json", request);
        }

        if (body == typeof(RegisterTenantCommand) || body == typeof(UpdateCredentialsCommand))
        {
            operation.Description = ApiExamples.SolHint;
        }

        foreach (var response in context.ApiDescription.SupportedResponseTypes)
        {
            var key = response.StatusCode.ToString(CultureInfo.InvariantCulture);
            if (operation.Responses is null || !operation.Responses.TryGetValue(key, out var documented))
            {
                continue;
            }

            if (response.StatusCode >= StatusCodes.Status400BadRequest)
            {
                SetExample(documented.Content, "application/problem+json", ApiExamples.Problem($"{context.ApiDescription.HttpMethod} {context.ApiDescription.RelativePath}", response.StatusCode));
            }
            else if (response.Type is not null && ApiExamples.Responses.TryGetValue(response.Type, out var success))
            {
                SetExample(documented.Content, "application/json", success);
            }
        }

        var format = operation.Parameters?.OfType<OpenApiParameter>().FirstOrDefault(p => p.Name == "format");
        if (format?.Schema is OpenApiSchema schema)
        {
            schema.Enum = [JsonValue.Create("a4"), JsonValue.Create("ticket80"), JsonValue.Create("ticket58")];
            schema.Default = JsonValue.Create("a4");
        }
    }

    private static void SetExample(IDictionary<string, OpenApiMediaType>? content, string type, string json)
    {
        if (content is not null && content.TryGetValue(type, out var media))
        {
            media.Example = JsonNode.Parse(json);
        }
    }
}
