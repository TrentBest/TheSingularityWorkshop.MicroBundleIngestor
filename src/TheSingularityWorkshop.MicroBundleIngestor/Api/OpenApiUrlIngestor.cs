using System.Text.Json;

namespace TheSingularityWorkshop.MicroBundleIngestor.Api;

public sealed class OpenApiUrlIngestor(HttpClient httpClient)
{
    private const int MaximumSchemaDepth = 3;

    public async Task<ApiExperienceDefinition> IngestAsync(
        Uri sourceUrl,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sourceUrl);

        using var response = await httpClient.GetAsync(sourceUrl, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("The supplied OpenAPI/Swagger document must be a JSON object.");

        if (!root.TryGetProperty("openapi", out _) &&
            !root.TryGetProperty("swagger", out _))
        {
            throw new InvalidDataException(
                "The supplied URL did not return an OpenAPI/Swagger JSON document.");
        }

        var info = root.TryGetProperty("info", out var infoElement) ? infoElement : default;
        var title = GetString(info, "title") ?? sourceUrl.Host;

        return new ApiExperienceDefinition(
            sourceUrl.AbsoluteUri,
            title,
            GetString(info, "description"),
            GetString(info, "version"),
            ParseServers(root),
            ParseOperations(root),
            ParseSecuritySchemes(root),
            ParseSecurityRequirements(root, "security"));
    }

    private static IReadOnlyList<ApiSecuritySchemeDefinition> ParseSecuritySchemes(JsonElement root)
    {
        JsonElement schemes;
        if (root.TryGetProperty("components", out var components) &&
            components.ValueKind == JsonValueKind.Object &&
            components.TryGetProperty("securitySchemes", out var componentSchemes))
        {
            schemes = componentSchemes;
        }
        else if (root.TryGetProperty("securityDefinitions", out var swaggerSchemes))
        {
            schemes = swaggerSchemes;
        }
        else
        {
            return [];
        }

        if (schemes.ValueKind != JsonValueKind.Object)
            return [];

        return schemes.EnumerateObject()
            .Where(entry => entry.Value.ValueKind == JsonValueKind.Object)
            .Select(entry =>
            {
                var scheme = entry.Value;
                var type = GetString(scheme, "type") ??
                    (GetString(scheme, "flow") is not null ? "oauth2" : "unknown");
                var flows = ParseOAuthFlows(scheme);
                return new ApiSecuritySchemeDefinition(
                    entry.Name,
                    type,
                    GetString(scheme, "description"),
                    GetString(scheme, "name"),
                    GetString(scheme, "in"),
                    GetString(scheme, "scheme") ??
                        (string.Equals(type, "basic", StringComparison.OrdinalIgnoreCase) ? "basic" : null),
                    GetString(scheme, "bearerFormat"),
                    GetString(scheme, "openIdConnectUrl"),
                    flows);
            })
            .ToArray();
    }

    private static IReadOnlyDictionary<string, ApiOAuthFlowDefinition> ParseOAuthFlows(JsonElement scheme)
    {
        var flows = new Dictionary<string, ApiOAuthFlowDefinition>(StringComparer.Ordinal);
        if (scheme.TryGetProperty("flows", out var flowDefinitions) &&
            flowDefinitions.ValueKind == JsonValueKind.Object)
        {
            foreach (var flow in flowDefinitions.EnumerateObject())
            {
                if (flow.Value.ValueKind == JsonValueKind.Object)
                    flows[flow.Name] = ParseOAuthFlow(flow.Value);
            }
        }
        else if (GetString(scheme, "flow") is { } swaggerFlow)
        {
            var normalizedFlow = swaggerFlow switch
            {
                "accessCode" => "authorizationCode",
                "application" => "clientCredentials",
                _ => swaggerFlow
            };
            flows[normalizedFlow] = ParseOAuthFlow(scheme);
        }

        return flows;
    }

    private static ApiOAuthFlowDefinition ParseOAuthFlow(JsonElement flow)
    {
        var scopes = new Dictionary<string, string>(StringComparer.Ordinal);
        if (flow.TryGetProperty("scopes", out var scopeDefinitions) &&
            scopeDefinitions.ValueKind == JsonValueKind.Object)
        {
            foreach (var scope in scopeDefinitions.EnumerateObject())
            {
                if (scope.Value.ValueKind == JsonValueKind.String)
                    scopes[scope.Name] = scope.Value.GetString()!;
            }
        }

        return new ApiOAuthFlowDefinition(
            GetString(flow, "authorizationUrl"),
            GetString(flow, "tokenUrl"),
            GetString(flow, "refreshUrl"),
            scopes);
    }

    private static IReadOnlyList<ApiSecurityRequirementDefinition>? ParseSecurityRequirements(
        JsonElement owner,
        string propertyName)
    {
        if (!owner.TryGetProperty(propertyName, out var requirements) ||
            requirements.ValueKind != JsonValueKind.Array)
            return null;

        var parsed = new List<ApiSecurityRequirementDefinition>();
        foreach (var requirement in requirements.EnumerateArray())
        {
            if (requirement.ValueKind != JsonValueKind.Object)
                continue;

            var schemes = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            foreach (var scheme in requirement.EnumerateObject())
            {
                IReadOnlyList<string> scopes = scheme.Value.ValueKind == JsonValueKind.Array
                    ? scheme.Value.EnumerateArray()
                        .Where(value => value.ValueKind == JsonValueKind.String)
                        .Select(value => value.GetString()!)
                        .ToArray()
                    : Array.Empty<string>();
                schemes[scheme.Name] = scopes;
            }

            parsed.Add(new ApiSecurityRequirementDefinition(schemes));
        }

        return parsed;
    }

    private static IReadOnlyList<ApiServerDefinition> ParseServers(JsonElement root)
    {
        if (!root.TryGetProperty("servers", out var servers) ||
            servers.ValueKind != JsonValueKind.Array)
            return [];

        return servers.EnumerateArray()
            .Select(server => new ApiServerDefinition(
                GetString(server, "url") ?? string.Empty,
                GetString(server, "description")))
            .Where(server => !string.IsNullOrWhiteSpace(server.Url))
            .ToArray();
    }

    private static IReadOnlyList<ApiOperationDefinition> ParseOperations(JsonElement root)
    {
        if (!root.TryGetProperty("paths", out var paths) ||
            paths.ValueKind != JsonValueKind.Object)
            return [];

        var operations = new List<ApiOperationDefinition>();

        foreach (var path in paths.EnumerateObject())
        {
            if (path.Value.ValueKind != JsonValueKind.Object)
                continue;

            foreach (var method in path.Value.EnumerateObject())
            {
                if (!IsHttpMethod(method.Name) || method.Value.ValueKind != JsonValueKind.Object)
                    continue;

                var operation = method.Value;
                var operationId = GetString(operation, "operationId")
                    ?? $"{method.Name.ToUpperInvariant()} {path.Name}";

                operations.Add(new ApiOperationDefinition(
                    operationId,
                    method.Name.ToUpperInvariant(),
                    path.Name,
                    GetString(operation, "summary"),
                    GetString(operation, "description"),
                    ParseParameters(root, path.Value, operation),
                    ParseResponses(root, operation),
                    ParseRequestBody(root, operation),
                    ParseSecurityRequirements(operation, "security")));
            }
        }

        return operations;
    }

    private static IReadOnlyList<ApiParameterDefinition> ParseParameters(
        JsonElement root,
        JsonElement path,
        JsonElement operation)
    {
        var parameters = new List<ApiParameterDefinition>();
        AddParameters(root, path, parameters);
        AddParameters(root, operation, parameters);
        return parameters;
    }

    private static void AddParameters(
        JsonElement root,
        JsonElement owner,
        List<ApiParameterDefinition> parameters)
    {
        if (!owner.TryGetProperty("parameters", out var parameterArray) ||
            parameterArray.ValueKind != JsonValueKind.Array)
            return;

        foreach (var parameterReference in parameterArray.EnumerateArray())
        {
            var resolvedParameter = ResolveLocalReference(root, parameterReference);
            if (resolvedParameter is not { ValueKind: JsonValueKind.Object } parameter)
                continue;

            var name = GetString(parameter, "name");
            var location = GetString(parameter, "in");
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(location))
                continue;

            ApiSchemaDefinition? schemaDefinition = null;
            if (parameter.TryGetProperty("schema", out var schemaElement))
                schemaDefinition = ParseSchema(root, schemaElement);

            var schemaType = schemaDefinition?.Type ?? GetString(parameter, "type");
            var allowedValues = schemaDefinition?.AllowedValues ?? ParseEnum(parameter);

            var definition = new ApiParameterDefinition(
                name,
                location,
                GetBoolean(parameter, "required"),
                schemaType,
                GetString(parameter, "description"),
                allowedValues,
                schemaDefinition);

            var existingIndex = parameters.FindIndex(existing =>
                string.Equals(existing.Name, name, StringComparison.Ordinal) &&
                string.Equals(existing.Location, location, StringComparison.Ordinal));

            if (existingIndex >= 0)
                parameters[existingIndex] = definition;
            else
                parameters.Add(definition);
        }
    }

    private static ApiRequestBodyDefinition? ParseRequestBody(JsonElement root, JsonElement operation)
    {
        if (!operation.TryGetProperty("requestBody", out var requestBodyReference))
            return null;

        var resolvedRequestBody = ResolveLocalReference(root, requestBodyReference);
        if (resolvedRequestBody is not { ValueKind: JsonValueKind.Object } requestBody)
            return null;

        string? contentType = null;
        ApiSchemaDefinition? schemaDefinition = null;

        if (requestBody.TryGetProperty("content", out var content) &&
            content.ValueKind == JsonValueKind.Object)
        {
            var mediaType = content.EnumerateObject().FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(mediaType.Name))
            {
                contentType = mediaType.Name;
                if (mediaType.Value.ValueKind == JsonValueKind.Object &&
                    mediaType.Value.TryGetProperty("schema", out var schema))
                    schemaDefinition = ParseSchema(root, schema);
            }
        }

        return new ApiRequestBodyDefinition(
            GetBoolean(requestBody, "required"),
            GetString(requestBody, "description"),
            contentType,
            schemaDefinition?.Type,
            schemaDefinition);
    }

    private static IReadOnlyList<ApiResponseDefinition> ParseResponses(JsonElement root, JsonElement operation)
    {
        if (!operation.TryGetProperty("responses", out var responses) ||
            responses.ValueKind != JsonValueKind.Object)
            return [];

        var definitions = new List<ApiResponseDefinition>();

        foreach (var response in responses.EnumerateObject())
        {
            var resolvedResponse = ResolveLocalReference(root, response.Value);
            if (resolvedResponse is not { ValueKind: JsonValueKind.Object } responseObject)
                continue;

            string? contentType = null;
            ApiSchemaDefinition? schemaDefinition = null;

            if (responseObject.TryGetProperty("content", out var content) &&
                content.ValueKind == JsonValueKind.Object)
            {
                var mediaType = content.EnumerateObject().FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(mediaType.Name))
                {
                    contentType = mediaType.Name;
                    if (mediaType.Value.ValueKind == JsonValueKind.Object &&
                        mediaType.Value.TryGetProperty("schema", out var schema))
                        schemaDefinition = ParseSchema(root, schema);
                }
            }

            definitions.Add(new ApiResponseDefinition(
                response.Name,
                GetString(responseObject, "description"),
                schemaDefinition?.Type,
                contentType,
                schemaDefinition));
        }

        return definitions;
    }

    private static ApiSchemaDefinition? ParseSchema(
        JsonElement root,
        JsonElement schemaElement,
        int depth = 0)
    {
        if (IsOpenApi31(root) &&
            schemaElement.ValueKind == JsonValueKind.Object &&
            schemaElement.TryGetProperty("$ref", out _))
        {
            var referencedElement = ResolveLocalReference(root, schemaElement);
            if (referencedElement is not { ValueKind: JsonValueKind.Object })
                return null;

            var referencedSchema = ParseSchema(root, referencedElement.Value, depth);
            var siblingSchemaElement = CreateReferenceSiblingSchema(schemaElement);
            if (referencedSchema is null || siblingSchemaElement is null)
                return referencedSchema;

            using var siblingDocument = JsonDocument.Parse(siblingSchemaElement);
            var siblingSchema = ParseSchema(root, siblingDocument.RootElement, depth);
            return siblingSchema is null
                ? referencedSchema
                : referencedSchema with
                {
                    AllOf = (referencedSchema.AllOf ?? [])
                        .Append(siblingSchema)
                        .ToArray()
                };
        }

        var resolved = ResolveLocalReference(root, schemaElement);
        if (resolved is not { ValueKind: JsonValueKind.Object } schema)
            return null;

        var properties = new List<ApiSchemaPropertyDefinition>();
        ApiSchemaDefinition? items = null;

        IReadOnlyList<ApiSchemaDefinition>? allOf = null;
        IReadOnlyList<ApiSchemaDefinition>? oneOf = null;
        IReadOnlyList<ApiSchemaDefinition>? anyOf = null;
        ApiSchemaDefinition? not = null;
        ApiSchemaDefinition? additionalPropertiesSchema = null;
        var additionalPropertiesAllowed = ParseAdditionalProperties(root, schema, depth, out additionalPropertiesSchema);
        var discriminator = ParseDiscriminator(schema);

        if (depth < MaximumSchemaDepth)
        {
            if (schema.TryGetProperty("properties", out var propertyObject) &&
                propertyObject.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in propertyObject.EnumerateObject())
                {
                    var propertySchema = ParseSchema(root, property.Value, depth + 1);
                    if (propertySchema is not null)
                        properties.Add(new ApiSchemaPropertyDefinition(property.Name, propertySchema));
                }
            }

            if (schema.TryGetProperty("items", out var itemSchema))
                items = ParseSchema(root, itemSchema, depth + 1);

            allOf = ParseSchemaArray(root, schema, "allOf", depth + 1);
            oneOf = ParseSchemaArray(root, schema, "oneOf", depth + 1);
            anyOf = ParseSchemaArray(root, schema, "anyOf", depth + 1);
            if (schema.TryGetProperty("not", out var notSchema))
                not = ParseSchema(root, notSchema, depth + 1);
        }

        var schemaTypes = ParseSchemaTypes(schema);

        return new ApiSchemaDefinition(
            schemaTypes.FirstOrDefault(type => !string.Equals(type, "null", StringComparison.Ordinal))
                ?? schemaTypes.FirstOrDefault(),
            GetString(schema, "format"),
            GetBoolean(schema, "nullable") || schemaTypes.Contains("null", StringComparer.Ordinal),
            ParseEnum(schema),
            properties,
            items,
            GetDecimal(schema, "minimum"),
            GetDecimal(schema, "maximum"),
            GetInteger(schema, "minLength"),
            GetInteger(schema, "maxLength"),
            GetInteger(schema, "minItems"),
            GetInteger(schema, "maxItems"),
            ParseStringArray(schema, "required"),
            GetString(schema, "pattern"),
            GetInteger(schema, "minProperties"),
            GetInteger(schema, "maxProperties"),
            ParseEnumValues(schema),
            allOf,
            oneOf,
            anyOf,
            not,
            additionalPropertiesAllowed,
            additionalPropertiesSchema,
            discriminator,
            schemaTypes,
            ParseExclusiveBound(root, schema, "exclusiveMinimum", "minimum"),
            ParseExclusiveBound(root, schema, "exclusiveMaximum", "maximum"));
    }

    private static bool IsOpenApi31(JsonElement root) =>
        root.TryGetProperty("openapi", out var version) &&
        version.ValueKind == JsonValueKind.String &&
        version.GetString() is { } value &&
        value.StartsWith("3.1", StringComparison.Ordinal);

    private static byte[]? CreateReferenceSiblingSchema(JsonElement referenceObject)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var property in referenceObject.EnumerateObject())
            {
                if (!string.Equals(property.Name, "$ref", StringComparison.Ordinal))
                    property.WriteTo(writer);
            }
            writer.WriteEndObject();
        }

        var bytes = stream.ToArray();
        using var document = JsonDocument.Parse(bytes);
        return document.RootElement.EnumerateObject().Any() ? bytes : null;
    }

    private static IReadOnlyList<ApiSchemaDefinition>? ParseSchemaArray(
        JsonElement root,
        JsonElement schema,
        string propertyName,
        int depth)
    {
        if (!schema.TryGetProperty(propertyName, out var schemas) ||
            schemas.ValueKind != JsonValueKind.Array)
            return null;

        return schemas.EnumerateArray()
            .Select(item => ParseSchema(root, item, depth))
            .Where(item => item is not null)
            .Select(item => item!)
            .ToArray();
    }

    private static bool? ParseAdditionalProperties(
        JsonElement root,
        JsonElement schema,
        int depth,
        out ApiSchemaDefinition? additionalPropertiesSchema)
    {
        additionalPropertiesSchema = null;
        if (!schema.TryGetProperty("additionalProperties", out var value))
            return null;

        if (value.ValueKind == JsonValueKind.True)
            return true;
        if (value.ValueKind == JsonValueKind.False)
            return false;
        if (value.ValueKind == JsonValueKind.Object)
        {
            if (depth < MaximumSchemaDepth)
                additionalPropertiesSchema = ParseSchema(root, value, depth + 1);
            return null;
        }

        return null;
    }

    private static ApiDiscriminatorDefinition? ParseDiscriminator(JsonElement schema)
    {
        if (!schema.TryGetProperty("discriminator", out var value) ||
            value.ValueKind != JsonValueKind.Object)
            return null;

        var propertyName = GetString(value, "propertyName");
        if (string.IsNullOrWhiteSpace(propertyName))
            return null;

        var mapping = new Dictionary<string, string>(StringComparer.Ordinal);
        if (value.TryGetProperty("mapping", out var mappingElement) &&
            mappingElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var entry in mappingElement.EnumerateObject())
            {
                if (entry.Value.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(entry.Value.GetString()))
                    mapping[entry.Name] = entry.Value.GetString()!;
            }
        }

        return new ApiDiscriminatorDefinition(propertyName, mapping);
    }

    private static IReadOnlyList<string> ParseSchemaTypes(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object ||
            !schema.TryGetProperty("type", out var type))
            return [];

        if (type.ValueKind == JsonValueKind.String)
            return [type.GetString()!];

        if (type.ValueKind != JsonValueKind.Array)
            return [];

        return type.EnumerateArray()
            .Where(value => value.ValueKind == JsonValueKind.String)
            .Select(value => value.GetString()!)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static IReadOnlyList<JsonElement> ParseEnumValues(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty("enum", out var values) ||
            values.ValueKind != JsonValueKind.Array)
            return [];

        return values.EnumerateArray()
            .Select(value => value.Clone())
            .ToArray();
    }

    private const int MaximumLocalReferenceHops = 16;

    private static JsonElement? ResolveLocalReference(JsonElement root, JsonElement element)
    {
        var current = element;
        var visitedReferences = new HashSet<string>(StringComparer.Ordinal);

        while (current.ValueKind == JsonValueKind.Object &&
               current.TryGetProperty("$ref", out var referenceElement))
        {
            if (visitedReferences.Count >= MaximumLocalReferenceHops ||
                referenceElement.ValueKind != JsonValueKind.String)
                return null;

            var reference = referenceElement.GetString();
            if (string.IsNullOrWhiteSpace(reference) ||
                !reference.StartsWith("#/", StringComparison.Ordinal) ||
                !visitedReferences.Add(reference))
                return null;

            var target = ResolveJsonPointer(root, reference);
            if (target is null)
                return null;

            current = target.Value;
        }

        return current;
    }

    private static JsonElement? ResolveJsonPointer(JsonElement root, string reference)
    {
        var current = root;
        foreach (var rawSegment in reference[2..].Split('/'))
        {
            var segment = Uri.UnescapeDataString(rawSegment)
                .Replace("~1", "/", StringComparison.Ordinal)
                .Replace("~0", "~", StringComparison.Ordinal);

            if (current.ValueKind == JsonValueKind.Object)
            {
                if (!current.TryGetProperty(segment, out var next))
                    return null;
                current = next;
            }
            else if (current.ValueKind == JsonValueKind.Array &&
                     int.TryParse(segment, out var index) &&
                     index >= 0 &&
                     index < current.GetArrayLength())
            {
                current = current[index];
            }
            else
            {
                return null;
            }
        }

        return current;
    }

    private static IReadOnlyList<string> ParseEnum(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty("enum", out var values) ||
            values.ValueKind != JsonValueKind.Array)
            return [];

        return values.EnumerateArray()
            .Where(value => value.ValueKind == JsonValueKind.String)
            .Select(value => value.GetString()!)
            .ToArray();
    }

    private static IReadOnlyList<string> ParseStringArray(JsonElement element, string propertyName)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty(propertyName, out var values) ||
            values.ValueKind != JsonValueKind.Array)
            return [];

        return values.EnumerateArray()
            .Where(value => value.ValueKind == JsonValueKind.String)
            .Select(value => value.GetString()!)
            .ToArray();
    }

    private static decimal? ParseExclusiveBound(
        JsonElement root,
        JsonElement schema,
        string exclusiveProperty,
        string inclusiveProperty)
    {
        if (schema.ValueKind != JsonValueKind.Object ||
            !schema.TryGetProperty(exclusiveProperty, out var exclusive))
            return null;

        if (exclusive.ValueKind == JsonValueKind.Number &&
            exclusive.TryGetDecimal(out var numericBound))
            return numericBound;

        // OpenAPI 3.0 and Swagger 2 use the JSON Schema Draft 4 boolean form:
        // exclusiveMinimum: true promotes minimum to a strict lower bound.
        var isLegacyDialect = root.TryGetProperty("swagger", out _) ||
            (GetString(root, "openapi")?.StartsWith("3.0", StringComparison.Ordinal) ?? false);

        return isLegacyDialect &&
            exclusive.ValueKind == JsonValueKind.True
                ? GetDecimal(schema, inclusiveProperty)
                : null;
    }

    private static decimal? GetDecimal(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(propertyName, out var value) &&
        value.ValueKind == JsonValueKind.Number &&
        value.TryGetDecimal(out var number)
            ? number
            : null;

    private static int? GetInteger(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(propertyName, out var value) &&
        value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out var number)
            ? number
            : null;

    private static bool IsHttpMethod(string name) =>
        name.Equals("get", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("post", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("put", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("patch", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("delete", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("head", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("options", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("trace", StringComparison.OrdinalIgnoreCase);

    private static string? GetString(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(propertyName, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool GetBoolean(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(propertyName, out var value) &&
        value.ValueKind == JsonValueKind.True;
}
