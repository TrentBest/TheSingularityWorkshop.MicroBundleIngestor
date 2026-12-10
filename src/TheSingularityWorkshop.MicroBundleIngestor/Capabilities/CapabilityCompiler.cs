using TheSingularityWorkshop.MicroBundleIngestor.Api;

namespace TheSingularityWorkshop.MicroBundleIngestor.Capabilities;

public static class CapabilityCompiler
{
    public static CapabilityDefinition Compile(ApiExperienceDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var operations = definition.Operations
            .Select(operation =>
            {
                var inputs = operation.Parameters
                    .Select(parameter => new CapabilityPortDefinition(
                        parameter.Name,
                        CapabilityPortDirection.Input,
                        parameter.SchemaType ?? "string",
                        parameter.Required,
                        InferSemanticType(parameter),
                        parameter.AllowedValues,
                        parameter.Schema))
                    .ToList();

                if (operation.RequestBody is { } requestBody)
                {
                    inputs.Add(new CapabilityPortDefinition(
                        "body",
                        CapabilityPortDirection.Input,
                        requestBody.SchemaType ?? "unknown",
                        requestBody.Required,
                        InferRequestBodySemanticType(requestBody),
                        requestBody.Schema?.AllowedValues ?? [],
                        requestBody.Schema));
                }

                var outputs = operation.Responses
                    .Select(response => new CapabilityPortDefinition(
                        $"response-{response.StatusCode}",
                        CapabilityPortDirection.Output,
                        response.SchemaType ?? "unknown",
                        false,
                        InferResponseSemanticType(response),
                        response.Schema?.AllowedValues ?? [],
                        response.Schema))
                    .ToArray();

                return new CapabilityOperationDefinition(
                    operation.OperationId,
                    operation.Summary ?? operation.OperationId,
                    operation.Method,
                    operation.Path,
                    inputs,
                    outputs,
                    operation.SecurityRequirements ?? definition.SecurityRequirements);
            })
            .ToArray();

        return new CapabilityDefinition(
            $"{definition.Title.Trim()}:{definition.ApiVersion ?? "unversioned"}",
            definition.Title,
            CapabilityKind.RemoteApi,
            definition.SourceUrl,
            definition.ApiVersion,
            operations,
            [],
            definition.SecuritySchemes,
            definition.SecurityRequirements);
    }

    private static string? InferSemanticType(ApiParameterDefinition parameter)
    {
        if (parameter.Name.Contains("latitude", StringComparison.OrdinalIgnoreCase) ||
            parameter.Name.Contains("longitude", StringComparison.OrdinalIgnoreCase))
            return "geographic-coordinate";

        if (parameter.Name.Contains("location", StringComparison.OrdinalIgnoreCase))
            return "location";

        if (parameter.AllowedValues.Count > 0)
            return "enumeration";

        return null;
    }

    private static string? InferRequestBodySemanticType(ApiRequestBodyDefinition requestBody) =>
        requestBody.ContentType?.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) == true
            ? "json"
            : requestBody.ContentType;

    private static string? InferResponseSemanticType(ApiResponseDefinition response) =>
        response.ContentType?.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) == true
            ? "json"
            : response.ContentType;
}
